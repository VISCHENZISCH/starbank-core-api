using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Sessions;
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
/// le dernier administrateur actif ne peut être ni désactivé ni rétrogradé.
/// </summary>
public class EmployeService(IStarBankDbContext db, IMotDePasseHasher hasher, TimeProvider horloge)
{
    public const string CodeCleUtilisee = "CleUtilisee";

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
            .Select(EmployeDto.From).ToList()
    };

    public async Task<EmployeDto> ObtenirAsync(Guid id, CancellationToken ct) =>
        EmployeDto.From(await db.Employes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct)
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

        var employe = new Employe
        {
            Matricule = matricule,
            Nom = req.Nom.Trim(),
            Login = req.Login,
            MotDePasseHash = hasher.Hasher(req.MotDePasse),
            Role = role,
            DoitChangerMotDePasse = true, // mot de passe choisi par la RH/l'admin : provisoire
            CleCreation = cle
        };
        employe.OuvrirEnrolement(Maintenant());
        db.Employes.Add(employe);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (cle is { } cleDejaVue)
        {
            // Deux envois simultanés avec la même clé : l'index unique a refusé le second, qui reçoit le compte du premier.
            db.Employes.Entry(employe).State = EntityState.Detached;
            if (await TrouverParCleAsync(cleDejaVue, ct) is { } premier)
                return (Rejouer(premier, matricule, req.Login, role), false);
            throw;
        }
        return (EmployeDto.From(employe), true);
    }

    private static EmployeDto Rejouer(Employe existant, string matricule, string login, Role role)
    {
        if (existant.Matricule != matricule || existant.Login != login || existant.Role != role)
            throw new DomainException("Cette clé a déjà servi pour la création d'un autre employé.", CodeCleUtilisee);
        return EmployeDto.From(existant);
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
                        || ((j.Action.StartsWith("POST api/auth/connexion") || j.Action.StartsWith("POST api/auth/second-facteur"))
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
        cible.VersionJeton++; // un défi de connexion en cours ne survit pas à une désactivation suivie d'une réactivation
        await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.Desactivation, Maintenant(), ct);
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

    public async Task<EmployeDto> ReactiverAsync(Guid id, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "réactiver", ct);
        cible.Actif = true;
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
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
        cible.VersionJeton++;
        await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.ReinitialisationSecondFacteur, Maintenant(), ct);
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

    public async Task<EmployeDto> ChangerRoleAsync(Guid id, ChangerRoleRequest req, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "changer le rôle de", ct);
        var role = req.Role!.Value; // validé (400 si absent) avant l'appel
        var acteur = await ChargerAsync(acteurId, ct);
        if (role != cible.Role) VerifierRoleAttribuable(role, acteur);
        if (cible.Role == Role.Administrateur && role != Role.Administrateur)
            await VerifierPasDernierAdministrateurAsync(cible, ct);

        // Le jeton porte l'ancien rôle et est déjà refusé (contrôle du rôle à chaque requête) : ses sessions sont fermées
        // pour que la liste des sessions ouvertes ne montre pas une session morte.
        if (cible.Role != role)
            await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.ChangementRole, Maintenant(), ct);
        cible.Role = role;
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

    public async Task<EmployeDto> ReinitialiserMotDePasseAsync(
        Guid id, ReinitialiserMotDePasseRequest req, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "réinitialiser le mot de passe de", ct);
        if (!cible.SecondFacteurActif && (await ChargerAsync(acteurId, ct)).Role != Role.Administrateur)
            throw new AccesRefuseException(
                "Second facteur non enrôlé : seul un administrateur peut réinitialiser le mot de passe de ce compte.");
        cible.MotDePasseHash = hasher.Hasher(req.NouveauMotDePasse);
        cible.DoitChangerMotDePasse = true; // mot de passe connu de la RH/l'admin : provisoire
        cible.EchecsMotDePasse = 0;
        cible.VerrouilleJusqua = null;
        cible.VersionJeton++; // le défi obtenu avec l'ancien mot de passe ne vaut plus rien
        if (!cible.SecondFacteurActif) cible.OuvrirEnrolement(Maintenant()); // seul un administrateur arrive ici : nouveau délai
        await SessionService.FermerDeEmployeAsync(db, cible.Id, FermetureSession.ReinitialisationMotDePasse, Maintenant(), ct);
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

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

    private async Task VerifierPasDernierAdministrateurAsync(Employe cible, CancellationToken ct)
    {
        if (cible.Role != Role.Administrateur || !cible.Actif) return;
        var autreAdmin = await db.Employes.AnyAsync(
            e => e.Id != cible.Id && e.Role == Role.Administrateur && e.Actif, ct);
        if (!autreAdmin)
            throw new DomainException("Opération impossible : c'est le dernier administrateur actif.");
    }
}
