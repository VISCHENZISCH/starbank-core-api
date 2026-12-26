using System.Globalization;
using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Conseil;
using StarBank.Application.Courriels;
using StarBank.Application.Ouvertures;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Clients;

public class ClientService(
    IStarBankDbContext db, IEmpreintePiece empreintes, ResumeurClients resumeur, FileCourriels courriels, TimeProvider horloge)
{
    public const string CodeCleUtilisee = "CleUtilisee";
    public const string CodeDoublon = "Doublon";
    public const string CodePieceRequise = "PieceRequise";
    public const string CodeRccmRequis = "RccmRequis";
    public const string CodeComptePrincipalIncoherent = "ComptePrincipalIncoherent";
    public const string CodeCoordonneesInchangees = "CoordonneesInchangees";
    public const string CodePrenomRequis = "PrenomRequis";
    public const string CodeDemandeParticulier = "DemandeParticulier";

    public const string ChampTelephone = "téléphone";
    public const string ChampEmail = "e-mail";
    public const string ChampPiece = "pièce d'identité";
    public const string ChampAdresse = "adresse";

    /// <summary>Clients visibles dans la portée : tous, ou ceux du conseiller.</summary>
    private static IQueryable<Client> DansPortee(IQueryable<Client> q, Portee portee)
    {
        var conseiller = portee.ConseillerId;
        return portee.ToutLeMonde ? q : q.Where(c => c.ConseillerId == conseiller);
    }

    public const int TailleParDefaut = 50;
    public const int TailleMax = 200;

    /// <summary>
    /// Une page de clients de la portée, par nom puis prénom (l'identifiant départage les homonymes d'une page à l'autre).
    /// Paginée : une seule requête ne rapporte jamais toute la clientèle.
    /// </summary>
    public async Task<ClientListeDto> ListerAsync(Portee portee, int page, int taille, CancellationToken ct)
    {
        var requete = DansPortee(db.Clients.AsNoTracking(), portee);
        var clients = await requete.OrderBy(c => c.Nom).ThenBy(c => c.Prenom).ThenBy(c => c.Id)
            .Skip(Pagination.Decalage(page, taille)).Take(taille).ToListAsync(ct);
        return new ClientListeDto
        {
            Total = await requete.CountAsync(ct),
            Page = page,
            Taille = taille,
            Elements = clients.Select(c => ClientDto.From(c)).ToList()
        };
    }

    public async Task<ClientDto> ObtenirAsync(Portee portee, Guid id, CancellationToken ct)
    {
        var client = await DansPortee(db.Clients.AsNoTracking(), portee).Include(c => c.Comptes)
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Client", id);
        return ClientDto.From(client, avecComptes: true);
    }

    /// <summary>
    /// Crée le client et son compte principal. Avec une clé d'idempotence déjà vue, renvoie le client créé la première fois
    /// (Cree = false) ; avec la même clé et un autre contenu : refus CleUtilisee. Règles : un particulier a un prénom et une pièce,
    /// un professionnel un RCCM, et le compte principal est Professionnel si et seulement si le client l'est. Puis doublons
    /// (téléphone, e-mail, pièce) : 409 avec le client existant. Depuis une demande du site, l'accès en ligne est ouvert et le code
    /// envoyé dans le même enregistrement ; la référence de la demande est rendue pour l'audit.
    /// </summary>
    public async Task<(ClientDto Client, bool Cree, string? Demande)> CreerAsync(NouveauClientRequest req, ActeurConseil acteur, Guid? cle, CancellationToken ct)
    {
        var conseillerId = ResoudreConseiller(req.ConseillerId, acteur);
        var prenom = (req.Prenom ?? string.Empty).Trim();
        var telephone = req.Telephone?.Trim() ?? string.Empty;
        var email = req.Email?.Trim() ?? string.Empty;

        if (cle is { } k && await TrouverParCleAsync(k, ct) is { } existant)
            return (RejouerCreation(existant, req, prenom, telephone, conseillerId), false, null);

        await VerifierConseillerAsync(conseillerId, ct);

        if (req.Type == TypeClient.Particulier && Texte.NumeroPiece(req.NumeroPiece).Length == 0)
            throw new DomainException("Un client particulier exige une pièce d'identité.", CodePieceRequise);
        if (req.Type == TypeClient.Professionnel && string.IsNullOrWhiteSpace(req.Rccm))
            throw new DomainException("Un client professionnel exige son numéro RCCM.", CodeRccmRequis);
        if ((req.Type == TypeClient.Professionnel) != (req.TypeComptePrincipal == TypeCompte.Professionnel))
            throw new DomainException("Le compte principal ne correspond pas au type de client.", CodeComptePrincipalIncoherent);

        var demande = req.DemandeId is { } demandeId ? await ChargerDemandeAsync(demandeId, req.Type, email, ct) : null;

        var empreinte = req.TypePiece is not null ? empreintes.Calculer(Texte.NumeroPiece(req.NumeroPiece)) : null;
        await VerifierDoublonsAsync(telephone, email, empreinte, acteur.PorteeAction(), null, ct);

        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var client = new Client
        {
            NumeroClient = Generateur.NumeroClient(),
            Nom = req.Nom.Trim(),
            Civilite = req.Type == TypeClient.Particulier ? req.Civilite : null,
            Prenom = prenom,
            Email = email,
            Telephone = telephone,
            Adresse = req.Adresse?.Trim() ?? string.Empty,
            DateNaissance = req.DateNaissanceLue(),
            Rccm = string.IsNullOrWhiteSpace(req.Rccm) ? null : req.Rccm.Trim(),
            ConseillerId = conseillerId,
            Type = req.Type,
            DateCreation = maintenant,
            CleCreation = cle
        };
        if (req.TypePiece is { } type)
        {
            var numero = Texte.NumeroPiece(req.NumeroPiece);
            client.DefinirPiece(type, numero, empreinte!, maintenant);
        }
        client.Comptes.Add(new Compte
        {
            NumeroCompte = Generateur.NumeroCompte(),
            Type = req.TypeComptePrincipal,
            Devise = req.Devise,
            Intitule = "Compte principal",
            DateOuverture = maintenant
        });

        db.Clients.Add(client);
        if (demande is not null)
        {
            demande.Accepter(client.Id, acteur.Id, maintenant);
            db.AccesEnLigne.Add(new AccesEnLigne { ClientId = client.Id, Etat = EtatAcces.Actif, ActiveLe = maintenant });
            courriels.Ajouter(TypeCourriel.CodeActivation, client.Id, email);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (cle is { } cleDejaVue)
        {
            // Deux envois simultanés avec la même clé : l'index unique a refusé le second, qui reçoit le client du premier.
            db.ChangeTracker.Clear(); // client, compte, demande, accès et e-mail du second envoi
            if (await TrouverParCleAsync(cleDejaVue, ct) is { } premier)
                return (RejouerCreation(premier, req, prenom, telephone, conseillerId), false, null);
            throw;
        }
        return (ClientDto.From(client, avecComptes: true), true, demande?.Reference);
    }

    private async Task<DemandeOuverture> ChargerDemandeAsync(Guid id, TypeClient type, string email, CancellationToken ct)
    {
        var demande = await OuvertureService.ChargerAsync(db, id, ct);
        if (type != TypeClient.Particulier)
            throw new DomainException("Une demande faite sur le site ouvre un compte de particulier.", CodeDemandeParticulier);
        if (email.Length == 0)
            throw new DomainException("L'adresse e-mail est obligatoire : le client y reçoit son numéro et son code d'activation.", ConseilService.CodeCourrielManquant);
        return demande;
    }

    /// <summary>
    /// Un conseiller crée dans son propre portefeuille (autre conseiller : 403) ; l'administrateur choisit un conseiller actif ou laisse
    /// vide (client sans conseiller attitré, que seuls les administrateurs voient dans le module Conseil). Le back-office n'envoie jamais
    /// ConseillerId.
    /// </summary>
    private static Guid? ResoudreConseiller(Guid? demande, ActeurConseil acteur)
    {
        if (acteur.EstAdministrateur) return demande;
        if (demande is not null && demande != acteur.Id)
            throw new AccesRefuseException("Un conseiller ne crée un client que dans son propre portefeuille.");
        return acteur.Id;
    }

    private Task<Client?> TrouverParCleAsync(Guid cle, CancellationToken ct) =>
        db.Clients.AsNoTracking().Include(c => c.Comptes).FirstOrDefaultAsync(c => c.CleCreation == cle, ct);

    private static ClientDto RejouerCreation(Client existant, NouveauClientRequest req, string prenom, string telephone, Guid? conseillerId)
    {
        var identique = existant.ConseillerId == conseillerId && existant.Type == req.Type
            && existant.Nom == req.Nom.Trim() && existant.Prenom == prenom
            && Texte.Chiffres(existant.Telephone) == Texte.Chiffres(telephone);
        if (!identique)
            throw new DomainException("Cette clé a déjà servi pour la création d'un autre client.", CodeCleUtilisee);
        return ClientDto.From(existant, avecComptes: true);
    }

    /// <summary>
    /// Même téléphone, même e-mail ou même pièce qu'un client existant : 409 avec le champ, et le client existant seulement s'il est
    /// dans la portée de l'auteur (le portefeuille d'un autre conseiller reste étanche : ni nom, ni encours, ni identifiant).
    /// <paramref name="saufClientId"/> : le client en cours de modification, qui n'est pas son propre doublon.
    /// </summary>
    private async Task VerifierDoublonsAsync(string telephone, string email, string? empreinte, Portee portee, Guid? saufClientId, CancellationToken ct)
    {
        var chiffres = Texte.Chiffres(telephone);
        var emailMin = email.ToLowerInvariant();
        var autres = db.Clients.AsNoTracking().Where(c => saufClientId == null || c.Id != saufClientId);
        Client? trouve = null;
        string? champ = null;

        if (chiffres.Length > 0 && await autres.FirstOrDefaultAsync(c => c.TelephoneChiffres == chiffres, ct) is { } parTelephone)
            (trouve, champ) = (parTelephone, ChampTelephone);
        else if (emailMin.Length > 0 && await autres.FirstOrDefaultAsync(c => c.Email.ToLower() == emailMin, ct) is { } parEmail)
            (trouve, champ) = (parEmail, ChampEmail);
        else if (empreinte is not null && await autres.FirstOrDefaultAsync(c => c.PieceEmpreinte == empreinte, ct) is { } parPiece)
            (trouve, champ) = (parPiece, ChampPiece);

        if (trouve is null) return;
        var message = $"Un client existe déjà avec ce même champ ({champ}).";
        if (!portee.ToutLeMonde && trouve.ConseillerId != portee.ConseillerId)
            throw new ConflitMetierException(CodeDoublon, message + " Il est suivi par un autre conseiller.",
                new Dictionary<string, string> { ["champ"] = champ! });
        var r = (await resumeur.ResumerAsync([trouve.Id], ct))[trouve.Id];
        var f = CultureInfo.InvariantCulture;
        throw new ConflitMetierException(CodeDoublon, message, new Dictionary<string, string>
        {
            ["champ"] = champ!,
            ["existantId"] = r.Id.ToString(),
            ["existantNumeroClient"] = r.NumeroClient,
            ["existantPrenom"] = r.Prenom,
            ["existantNom"] = r.Nom,
            ["existantType"] = r.Type.ToString(),
            ["existantNombreComptes"] = r.NombreComptes.ToString(f),
            ["existantEncours"] = r.Encours.ToString("0.##", f),
            ["existantAcces"] = r.Acces.ToString()
        });
    }

    /// <summary>Un conseiller ne modifie qu'un client de son portefeuille (404 sinon) et ne le confie pas à un autre (403).</summary>
    public async Task<ClientDto> ModifierAsync(Portee portee, Guid id, ModifierClientRequest req, CancellationToken ct)
    {
        var client = await DansPortee(db.Clients, portee).Include(c => c.Comptes).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Client", id);
        if (!portee.ToutLeMonde && req.ConseillerId != portee.ConseillerId)
            throw new AccesRefuseException("Un conseiller ne confie pas un client à un autre portefeuille.");
        // Un client resté chez un conseiller désactivé doit pouvoir être modifié sans être d'abord réaffecté.
        if (req.ConseillerId != client.ConseillerId) await VerifierConseillerAsync(req.ConseillerId, ct);

        var prenom = req.Prenom?.Trim() ?? string.Empty;
        if (client.Type == TypeClient.Particulier && prenom.Length == 0)
            throw new DomainException("Le prénom est obligatoire pour un particulier.", CodePrenomRequis);

        client.Nom = req.Nom.Trim();
        client.Prenom = prenom;
        client.ConseillerId = req.ConseillerId;
        client.Actif = req.Actif!.Value; // validé (400 si absent) avant l'appel
        await db.SaveChangesAsync(ct);
        return ClientDto.From(client, avecComptes: true);
    }

    /// <summary>
    /// Modifie téléphone, e-mail et adresse d'un client du portefeuille. Renvoie les champs réellement changés (noms seulement).
    /// Rien ne change : 409 CoordonneesInchangees ; téléphone ou e-mail d'un autre client : 409 Doublon, comme à la création.
    /// </summary>
    public async Task<CoordonneesModifieesDto> ModifierCoordonneesAsync(Portee portee, Guid id, ModifierCoordonneesRequest req, CancellationToken ct)
    {
        var client = await DansPortee(db.Clients, portee).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Client", id);

        var telephone = req.Telephone.Trim();
        var email = req.Email?.Trim() ?? string.Empty;
        var adresse = req.Adresse?.Trim() ?? string.Empty;

        var champs = new List<string>();
        if (Texte.Chiffres(telephone) != Texte.Chiffres(client.Telephone)) champs.Add(ChampTelephone);
        if (!string.Equals(email, client.Email, StringComparison.OrdinalIgnoreCase)) champs.Add(ChampEmail);
        if (!string.Equals(adresse, client.Adresse, StringComparison.Ordinal)) champs.Add(ChampAdresse);
        if (champs.Count == 0)
            throw new ConflitMetierException(CodeCoordonneesInchangees, "Les coordonnées sont identiques : rien à modifier.");

        await VerifierDoublonsAsync(
            champs.Contains(ChampTelephone) ? telephone : string.Empty, champs.Contains(ChampEmail) ? email : string.Empty,
            empreinte: null, portee, client.Id, ct);

        var ancienCourriel = client.ChangerCourriel(email, horloge.GetUtcNow().UtcDateTime);
        client.Telephone = telephone;
        client.Adresse = adresse;
        // L'ancienne adresse est prévenue : le vrai client peut réagir si le changement ne vient pas de lui.
        if (ancienCourriel is not null) courriels.Ajouter(TypeCourriel.AlerteChangementAdresse, client.Id, ancienCourriel);
        await db.SaveChangesAsync(ct);

        return new CoordonneesModifieesDto
        {
            ChampsChanges = champs,
            Coordonnees = new CoordonneesClientDto
            {
                Telephone = client.Telephone, Email = client.Email, Adresse = client.Adresse,
                DateNaissance = client.DateNaissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            }
        };
    }

    /// <summary>Renseigne ou remplace la pièce d'un client existant (empreinte et 4 derniers caractères seulement).</summary>
    public async Task DefinirPieceAsync(Portee portee, Guid id, PieceClientRequest req, CancellationToken ct)
    {
        var client = await DansPortee(db.Clients, portee).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Client", id);
        var numero = Texte.NumeroPiece(req.Numero);
        var empreinte = empreintes.Calculer(numero);
        await VerifierDoublonsAsync(string.Empty, string.Empty, empreinte, portee, client.Id, ct);
        client.DefinirPiece(req.Type!.Value, numero, empreinte, horloge.GetUtcNow().UtcDateTime); // Type validé (400 s'il manque)
        await db.SaveChangesAsync(ct);
    }

    private async Task VerifierConseillerAsync(Guid? conseillerId, CancellationToken ct)
    {
        if (conseillerId is null) return;
        var ok = await db.Employes.AnyAsync(
            e => e.Id == conseillerId && e.Actif && e.Role == Role.Conseiller, ct);
        if (!ok)
            throw new DomainException($"L'employé '{conseillerId}' n'est pas un conseiller actif.");
    }
}
