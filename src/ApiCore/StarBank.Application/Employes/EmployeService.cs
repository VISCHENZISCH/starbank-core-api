using System.Globalization;
using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Courriels;
using StarBank.Application.Sessions;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Employes;

/// <summary>
/// Règles de gestion des comptes employés :
/// seul un administrateur crée, modifie ou promeut un administrateur ;
/// seul un administrateur crée un comptable ou attribue ce rôle (le comptable valide les opérations : la RH ne doit pas
/// pouvoir tenir les deux côtés du contrôle à quatre yeux) ;
/// seul un administrateur réinitialise un second facteur, et la RH ne réinitialise le mot de passe que d'un compte au second
/// facteur actif (sinon, connaissant le nouveau mot de passe, elle pourrait enrôler sa propre application à la place de l'employé) ;
/// personne n'agit sur son propre compte (rôle, désactivation, réinitialisation) ;
/// le dernier administrateur actif ne peut être ni désactivé ni rétrogradé ;
/// un employé dont une caisse est ouverte ne change pas de rôle (il ne pourrait plus la clôturer) ; sa désactivation reste
/// possible, pour ne jamais retarder une coupure d'accès : un comptable clôture alors sa caisse.
/// </summary>
public class EmployeService(IStarBankDbContext db, IMotDePasseHasher hasher, FileCourriels courriels, TimeProvider horloge)
{
    public const string CodeCleUtilisee = "CleUtilisee";
    public const string CodeCourrielManquant = "CourrielManquant";
    public const string CodeCourrielInchange = "CourrielInchange";
    public const string CodeCaisseOuverte = "CaisseOuverte";

    /// <summary>Rôles que seul un administrateur crée ou attribue.</summary>
    public static readonly IReadOnlySet<Role> RolesReservesAdministrateur = new HashSet<Role> { Role.Administrateur, Role.Comptable };

    private static void VerifierRoleAttribuable(Role role, Employe acteur)
    {
        if (acteur.Role == Role.Administrateur || !RolesReservesAdministrateur.Contains(role)) return;
        throw new AccesRefuseException(role == Role.Administrateur
            ? "Seul un administrateur peut attribuer le rôle Administrateur."
            : "Seul un administrateur peut attribuer le rôle Comptable.");
    }

    public async Task<EmployeListeDto> ListerAsync(CancellationToken ct) => new()
    {
        Elements = (await db.Employes.AsNoTracking().OrderBy(e => e.Matricule).ToListAsync(ct))
            .Select(EmployeDto.PourGestion).ToList()
    };

    public async Task<EmployeDto> ObtenirAsync(Guid id, CancellationToken ct) =>
        EmployeDto.PourGestion(await db.Employes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException("Employé", id));

    /// <summary>
    /// Crée le compte. Avec une clé d'idempotence déjà vue, renvoie le compte créé la première fois (Cree = false)
    /// au lieu d'en créer un second ou de signaler un doublon ; avec la même clé et un autre contenu : refus CleUtilisee.
    /// </summary>
    public async Task<(EmployeDto Employe, bool Cree)> CreerAsync(
        NouvelEmployeRequest req, Guid acteurId, Guid? cle, CancellationToken ct)
    {
        var role = req.Role!.Value; // validé (400 si absent) avant l'appel
        var matricule = req.Matricule.Trim();

        var acteur = await ChargerAsync(acteurId, ct);
        VerifierRoleAttribuable(role, acteur);

        if (cle is { } k && await TrouverParCleAsync(k, ct) is { } existant)
            return (Rejouer(existant, matricule, req.Login, role), false);

        if (await db.Employes.AnyAsync(e => e.Matricule == matricule, ct))
            throw new DoublonException("Matricule", "Un employé avec ce matricule existe déjà.");
        // Sans tenir compte de la casse : « Admin » et « admin » seraient indiscernables pour qui lit le journal d'audit.
        var loginMin = req.Login.ToLowerInvariant();
        if (await db.Employes.AnyAsync(e => e.Login.ToLower() == loginMin, ct))
            throw new DoublonException("Login", "Un employé avec ce login existe déjà.");

        var parLien = string.IsNullOrEmpty(req.MotDePasse); // l'adresse est alors validée (400 si absente) avant l'appel
        var employe = new Employe
        {
            Matricule = matricule,
            Nom = req.Nom.Trim(),
            Login = req.Login,
            Email = Adresse(req.Email),
            // Sans mot de passe provisoire : une valeur que personne ne connaît, jusqu'à ce que l'employé suive son lien.
            MotDePasseHash = hasher.Hasher(parLien ? LienMotDePasse.Tirer() : req.MotDePasse!),
            Role = role,
            DoitChangerMotDePasse = true, // mot de passe choisi par la RH/l'admin, ou pas encore choisi
            CleCreation = cle
        };
        employe.OuvrirEnrolement(Maintenant());
        db.Employes.Add(employe);
        var courriel = parLien ? courriels.AjouterPourEmploye(TypeCourriel.LienMotDePasse, employe.Id, employe.Email!) : null;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (cle is { } cleDejaVue)
        {
            // Deux envois simultanés avec la même clé : l'index unique a refusé le second, qui reçoit le compte du premier.
            if (courriel is not null) db.Courriels.Entry(courriel).State = EntityState.Detached;
            db.Employes.Entry(employe).State = EntityState.Detached;
            if (await TrouverParCleAsync(cleDejaVue, ct) is { } premier)
                return (Rejouer(premier, matricule, req.Login, role), false);
            throw;
        }
        return (EmployeDto.PourGestion(employe), true);
    }

    private static EmployeDto Rejouer(Employe existant, string matricule, string login, Role role)
    {
        if (existant.Matricule != matricule || existant.Login != login || existant.Role != role)
            throw new DomainException("Cette clé a déjà servi pour la création d'un autre employé.", CodeCleUtilisee);
        return EmployeDto.PourGestion(existant);
    }

    /// <summary>Complément d'audit d'une création (« id=… ») : relie l'entrée POST api/employes au compte créé.</summary>
    public static string MarqueCreation(Guid id) => $"id={id}";

    private Task<Employe?> TrouverParCleAsync(Guid cle, CancellationToken ct) =>
        db.Employes.AsNoTracking().FirstOrDefaultAsync(e => e.CleCreation == cle, ct);

    /// <summary>
    /// Entrées du journal d'audit qui concernent l'employé : actions (hors lectures) sur sa ressource par d'autres
    /// ou par lui, et ses propres connexions (mot de passe et second facteur). Les plus récentes d'abord, 50 au plus.
    /// </summary>
    public async Task<JournalEmployeDto> JournalAsync(Guid id, CancellationToken ct)
    {
        var employe = await db.Employes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException("Employé", id);

        var ressource = $"/api/employes/{id}";
        var marqueLogin = $"(login={employe.Login})";
        var marqueCreation = $"({MarqueCreation(id)})";
        var entrees = await db.JournauxAudit.AsNoTracking()
            .Where(j => (j.Ressource.Contains(ressource) && !j.Action.StartsWith("GET"))
                        || (j.Action == "POST api/employes" && j.Ressource.Contains(marqueCreation))
                        || ((j.Action.StartsWith("POST api/auth/connexion") || j.Action.StartsWith("POST api/auth/second-facteur")
                             || j.Action.StartsWith("POST api/auth/choix-mot-de-passe"))
                            && (j.EmployeId == id || j.Ressource.Contains(marqueLogin))))
            .OrderByDescending(j => j.Horodatage)
            .Take(50)
            .ToListAsync(ct);

        var idsAuteurs = entrees.Where(j => j.EmployeId is not null).Select(j => j.EmployeId!.Value).Distinct().ToList();
        var logins = await db.Employes.AsNoTracking().Where(e => idsAuteurs.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.Login, ct);

        return new JournalEmployeDto
        {
            Entrees = entrees.Select(j => new EntreeJournalDto
            {
                Horodatage = DateTime.SpecifyKind(j.Horodatage, DateTimeKind.Utc),
                Auteur = j.EmployeId is { } a && logins.TryGetValue(a, out var login) ? login : "inconnu",
                Action = j.Action,
                Resultat = j.Resultat,
                Motif = j.Motif
            }).ToList()
        };
    }

    public async Task<EmployeDto> DesactiverAsync(Guid id, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "désactiver", ct);
        await VerifierPasDernierAdministrateurAsync(cible, ct);
        cible.Actif = false;
        cible.AnnulerLien();
        cible.VersionJeton++; // un défi de connexion en cours ne survit pas à une désactivation suivie d'une réactivation
        await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.Desactivation, Maintenant(), ct);
        await db.SaveChangesAsync(ct);
        return EmployeDto.PourGestion(cible);
    }

    public async Task<EmployeDto> ReactiverAsync(Guid id, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "réactiver", ct);
        VerifierRoleAttribuable(cible.Role, await ChargerAsync(acteurId, ct));
        cible.Actif = true;
        await db.SaveChangesAsync(ct);
        return EmployeDto.PourGestion(cible);
    }

    /// <summary>
    /// Efface l'enrôlement du second facteur : l'employé devra s'enrôler de nouveau à sa prochaine connexion.
    /// Les sessions en cours sont coupées (VersionJeton).
    /// </summary>
    public async Task<EmployeDto> ReinitialiserSecondFacteurAsync(Guid id, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "réinitialiser le second facteur de", ct);
        if ((await ChargerAsync(acteurId, ct)).Role != Role.Administrateur)
            throw new AccesRefuseException("Seul un administrateur peut réinitialiser le second facteur d'un employé.");
        cible.SecondFacteurSecret = null;
        cible.SecondFacteurActif = false;
        cible.EchecsSecondFacteur = 0;
        cible.SecondFacteurDernierPas = null;
        cible.OuvrirEnrolement(Maintenant());
        cible.AnnulerLien(); // un lien en circulation permettrait d'enrôler une autre application
        cible.VersionJeton++;
        await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.ReinitialisationSecondFacteur, Maintenant(), ct);
        await db.SaveChangesAsync(ct);
        return EmployeDto.PourGestion(cible);
    }

    public async Task<EmployeDto> ChangerRoleAsync(Guid id, ChangerRoleRequest req, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "changer le rôle de", ct);
        var role = req.Role!.Value; // validé (400 si absent) avant l'appel
        var acteur = await ChargerAsync(acteurId, ct);
        if (role != cible.Role) VerifierRoleAttribuable(role, acteur);
        if (cible.Role == Role.Administrateur && role != Role.Administrateur)
            await VerifierPasDernierAdministrateurAsync(cible, ct);
        if (cible.Role != role) await VerifierSansCaisseOuverteAsync(cible, ct);

        // Le jeton porte l'ancien rôle et est déjà refusé (contrôle du rôle à chaque requête) : ses sessions sont fermées
        // pour que la liste des sessions ouvertes ne montre pas une session morte.
        if (cible.Role != role)
            await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.ChangementRole, Maintenant(), ct);
        cible.Role = role;
        await db.SaveChangesAsync(ct);
        return EmployeDto.PourGestion(cible);
    }

    public async Task<EmployeDto> ReinitialiserMotDePasseAsync(
        Guid id, ReinitialiserMotDePasseRequest req, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "réinitialiser le mot de passe de", ct);
        await VerifierPeutReinitialiserAsync(cible, acteurId, "réinitialiser le mot de passe de ce compte", ct);
        cible.MotDePasseHash = hasher.Hasher(req.NouveauMotDePasse);
        cible.AnnulerLien();
        cible.DoitChangerMotDePasse = true; // mot de passe connu de la RH/l'admin : provisoire
        cible.EchecsMotDePasse = 0;
        cible.VerrouilleJusqua = null;
        cible.VersionJeton++; // le défi obtenu avec l'ancien mot de passe ne vaut plus rien
        if (!cible.SecondFacteurActif) cible.OuvrirEnrolement(Maintenant()); // seul un administrateur arrive ici : nouveau délai
        await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.ReinitialisationMotDePasse, Maintenant(), ct);
        await db.SaveChangesAsync(ct);
        return EmployeDto.PourGestion(cible);
    }

    /// <summary>
    /// Envoie à l'employé un lien pour choisir lui-même son mot de passe. L'actuel reste valable jusque-là : une panne
    /// d'e-mail ne bloque personne. Un lien déjà envoyé cesse de fonctionner tout de suite.
    /// </summary>
    public async Task<EmployeDto> EnvoyerLienAsync(Guid id, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "envoyer un lien de mot de passe à", ct);
        await VerifierPeutEcrireAsync(cible, acteurId, "envoyer un lien de mot de passe à ce compte", ct);
        VerifierRoleAttribuable(cible.Role, await ChargerAsync(acteurId, ct));
        if (!cible.Actif) throw new DomainException("Ce compte est désactivé : réactivez-le avant d'envoyer un lien.");
        if (cible.Email is null) throw new DomainException("Cet employé n'a pas d'adresse e-mail.", CodeCourrielManquant);

        cible.AnnulerLien();
        if (!cible.SecondFacteurActif) cible.OuvrirEnrolement(Maintenant()); // nouveau délai pour se connecter
        courriels.AjouterPourEmploye(TypeCourriel.LienMotDePasse, cible.Id, cible.Email);
        await db.SaveChangesAsync(ct);
        return EmployeDto.PourGestion(cible);
    }

    /// <summary>
    /// Change l'adresse e-mail et prévient l'ancienne. Mêmes droits que l'envoi d'un lien : l'adresse décide de qui le reçoit.
    /// Le lien envoyé à l'ancienne adresse est annulé.
    /// </summary>
    public async Task<EmployeDto> ModifierCourrielAsync(Guid id, ModifierCourrielRequest req, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "modifier l'adresse e-mail de", ct);
        await VerifierPeutEcrireAsync(cible, acteurId, "modifier l'adresse e-mail de ce compte", ct);
        VerifierRoleAttribuable(cible.Role, await ChargerAsync(acteurId, ct));
        var nouvelle = Adresse(req.Email);
        if (Texte.MemeCourriel(cible.Email, nouvelle))
            throw new ConflitMetierException(CodeCourrielInchange, "L'adresse e-mail est identique : rien à modifier.");

        if (cible.Email is { } ancienne) courriels.AjouterPourEmploye(TypeCourriel.AlerteChangementAdresse, cible.Id, ancienne);
        cible.Email = nouvelle;
        cible.AnnulerLien();
        await db.SaveChangesAsync(ct);
        return EmployeDto.PourGestion(cible);
    }

    private static string? Adresse(string? email) => string.IsNullOrWhiteSpace(email) ? null : email.Trim();

    /// <summary>Sans second facteur actif, qui choisit le mot de passe peut enrôler sa propre application : réservé à l'administrateur.</summary>
    private async Task VerifierPeutReinitialiserAsync(Employe cible, Guid acteurId, string action, CancellationToken ct)
    {
        if (!cible.SecondFacteurActif && (await ChargerAsync(acteurId, ct)).Role != Role.Administrateur)
            throw new AccesRefuseException($"Second facteur non enrôlé : seul un administrateur peut {action}.");
    }

    /// <summary>
    /// Un compte qui n'a jamais servi reste ouvert à la RH, qui vient de le créer : un lien expiré ou une faute de frappe dans
    /// l'adresse ne demandent pas d'administrateur. Ensuite, mêmes droits que la réinitialisation du mot de passe.
    /// </summary>
    private Task VerifierPeutEcrireAsync(Employe cible, Guid acteurId, string action, CancellationToken ct) =>
        cible.DerniereConnexion is null ? Task.CompletedTask : VerifierPeutReinitialiserAsync(cible, acteurId, action, ct);

    private DateTime Maintenant() => horloge.GetUtcNow().UtcDateTime;

    private async Task<Employe> ChargerAsync(Guid id, CancellationToken ct) =>
        await db.Employes.FirstOrDefaultAsync(e => e.Id == id, ct)
        ?? throw new NotFoundException("Employé", id);

    private async Task<Employe> ChargerCibleAsync(Guid id, Guid acteurId, string action, CancellationToken ct)
    {
        if (id == acteurId)
            throw new DomainException($"Vous ne pouvez pas {action} votre propre compte.");

        var cible = await ChargerAsync(id, ct);
        var acteur = await ChargerAsync(acteurId, ct);
        if (cible.Role == Role.Administrateur && acteur.Role != Role.Administrateur)
            throw new AccesRefuseException("Seul un administrateur peut agir sur le compte d'un administrateur.");
        return cible;
    }

    private async Task VerifierSansCaisseOuverteAsync(Employe cible, CancellationToken ct)
    {
        var jour = await db.Caisses.AsNoTracking()
            .Where(c => c.GuichetierId == cible.Id && c.ClotureeLe == null)
            .MinAsync(c => (DateOnly?)c.Jour, ct);
        if (jour is { } j)
            throw new DomainException(
                $"Sa caisse du {j.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} n'est pas clôturée : elle doit l'être avant de changer son rôle.",
                CodeCaisseOuverte);
    }

    private async Task VerifierPasDernierAdministrateurAsync(Employe cible, CancellationToken ct)
    {
        if (cible.Role != Role.Administrateur || !cible.Actif) return;
        var autreAdmin = await db.Employes.AnyAsync(
            e => e.Id != cible.Id && e.Role == Role.Administrateur && e.Actif, ct);
        if (!autreAdmin)
            throw new DomainException("Opération impossible : c'est le dernier administrateur actif.");
    }
}
