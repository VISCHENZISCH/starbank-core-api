using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Conseil;

/// <summary>
/// Module Conseil : portefeuille, fiches, comptes, accès en ligne. Un conseiller ne voit que ses clients (hors portefeuille : 404) ;
/// l'administrateur voit tous les portefeuilles. Le code d'activation n'est jamais conservé : seule son empreinte l'est.
/// </summary>
public partial class ConseilService(
    IStarBankDbContext db, ResumeurClients resumeur, MouvementsPortefeuille mouvements, IEmpreintePiece empreintes, IEnvoiCourriel courriels, TimeProvider horloge)
{
    public const string CodeAccesInexistant = "AccesInexistant";
    public const string CodeAccesDejaGele = "AccesDejaGele";
    public const string CodeAccesDejaActif = "AccesDejaActif";
    public const string CodeAccesNonActif = "AccesNonActif";
    public const string CodeAccesExistant = "AccesExistant";
    public const string CodeDemandeEnCours = "DemandeEnCours";
    public const string CodeDemandeDejaTraitee = DemandeAccesEnLigne.CodeDejaTraitee;
    public const string CodeCourrielManquant = "CourrielManquant";
    public const string CodeCourrielRecent = "CourrielRecent";
    public const string CodeClientInactif = "ClientInactif";

    /// <summary>
    /// Après un changement d'adresse e-mail, aucun code d'accès en ligne n'est envoyé pendant ce délai : un employé qui
    /// remplace l'adresse d'un client par la sienne n'obtient pas aussitôt l'accès, et l'ancienne adresse, avertie, laisse
    /// au client le temps de réagir.
    /// </summary>
    public static readonly TimeSpan DelaiCodeApresChangementCourriel = TimeSpan.FromHours(24);

    public const string SujetCode = "StarBank : votre code d'activation";

    public const string CanalAgence = "Agence";

    private const int TailleParDefaut = 20;
    private const int TailleMax = 100;
    private const int DemandesMax = 200;
    private const int JournalMax = 50;
    private static readonly TimeSpan FenetreConsultations = TimeSpan.FromMinutes(15);

    private DateTime Maintenant() => horloge.GetUtcNow().UtcDateTime;

    // ---------- Pagination et filtres ----------

    private static (int Page, int Taille) Paginer(int page, int taille, int total)
    {
        taille = taille <= 0 ? TailleParDefaut : Math.Min(taille, TailleMax);
        var derniere = Math.Max(1, (int)Math.Ceiling(total / (double)taille));
        return (Math.Clamp(page, 1, derniere), taille);
    }

    private static IQueryable<Client> Clients(IQueryable<Client> q, Portee p)
    {
        var conseiller = p.ConseillerId;
        return p.ToutLeMonde ? q : q.Where(c => c.ConseillerId == conseiller);
    }

    private static IQueryable<Compte> Comptes(IQueryable<Compte> q, Portee p)
    {
        var conseiller = p.ConseillerId;
        return p.ToutLeMonde ? q : q.Where(c => c.Client!.ConseillerId == conseiller);
    }

    private static IQueryable<Client> Filtrer(IQueryable<Client> q, FiltreClients filtre) => filtre switch
    {
        FiltreClients.Particuliers => q.Where(c => c.Type == TypeClient.Particulier),
        FiltreClients.Professionnels => q.Where(c => c.Type == TypeClient.Professionnel),
        FiltreClients.AccesActif => q.Where(c => c.Acces != null && c.Acces.Etat == EtatAcces.Actif),
        FiltreClients.AccesGele => q.Where(c => c.Acces != null && c.Acces.Etat == EtatAcces.Gele),
        FiltreClients.SansAcces => q.Where(c => c.Acces == null),
        _ => q
    };

    private static DateOnly Jour(DateTime utc) => Agence.Jour(utc);
    private static string Iso(DateOnly jour) => jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    private static StatutCompteConseil Statut(bool bloque) => bloque ? StatutCompteConseil.Bloque : StatutCompteConseil.Actif;

    // ---------- Portefeuille ----------

    public async Task<PortefeuilleClientsDto> ListerPortefeuilleAsync(
        Portee portee, FiltreClients filtre, string? q, int page, int taille, CancellationToken ct)
    {
        var resume = await ResumerPortefeuilleAsync(portee, ct);

        var requete = Filtrer(Clients(db.Clients.AsNoTracking(), portee), filtre);
        if (Texte.PourRecherche(q) is { Length: > 0 } recherche)
            requete = requete.Where(c => c.NomRecherche.Contains(recherche) || c.NumeroClient.ToLower().Contains(recherche));

        var total = await requete.CountAsync(ct);
        var (pageRetenue, tailleRetenue) = Paginer(page, taille, total);
        var ids = await requete.OrderBy(c => c.NomRecherche).ThenBy(c => c.NumeroClient)
            .Skip((pageRetenue - 1) * tailleRetenue).Take(tailleRetenue).Select(c => c.Id).ToListAsync(ct);
        var resumes = await resumeur.ResumerAsync(ids, ct);

        return new PortefeuilleClientsDto
        {
            Resume = resume,
            Clients = ids.Select(i => resumes[i]).ToList(),
            Total = total, Page = pageRetenue, Taille = tailleRetenue
        };
    }

    private async Task<ResumePortefeuilleDto> ResumerPortefeuilleAsync(Portee portee, CancellationToken ct)
    {
        var debutMois = Agence.DebutDuMois(horloge.GetUtcNow());
        var clients = Clients(db.Clients.AsNoTracking(), portee);
        var comptes = Comptes(db.Comptes.AsNoTracking(), portee);
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;

        var encours = await comptes.SumAsync(c => (decimal?)c.Solde, ct) ?? 0m;

        // Variation du mois : encours actuel contre encours d'il y a un mois, reconstitué en retirant les mouvements du mois.
        var pourcent = MouvementsPortefeuille.VariationPourcent(await mouvements.ListerAsync(portee, debutMois, ct), encours);

        return new ResumePortefeuilleDto
        {
            Clients = await clients.CountAsync(ct),
            NouveauxClientsMois = await clients.CountAsync(c => c.DateCreation >= debutMois, ct),
            Encours = encours,
            VariationEncoursMensuellePourcent = pourcent,
            ComptesOuvertsMois = await comptes.CountAsync(c => c.DateOuverture >= debutMois, ct),
            ComptesEpargneOuvertsMois = await comptes.CountAsync(c => c.DateOuverture >= debutMois && c.Type == TypeCompte.Epargne, ct),
            AccesEnLigneActifs = await db.AccesEnLigne.AsNoTracking()
                .CountAsync(a => a.Etat == EtatAcces.Actif && (tous || a.Client!.ConseillerId == conseiller), ct),
            DemandesAccesEnAttente = await CompterDemandesAsync(portee, ct)
        };
    }

    public Task<int> CompterDemandesAsync(Portee portee, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        return db.DemandesAcces.AsNoTracking()
            .CountAsync(d => d.Statut == StatutDemandeAcces.EnAttente && (tous || d.Client!.ConseillerId == conseiller), ct);
    }

    // ---------- Fiche ----------

    public async Task<FicheClientDto> LireFicheAsync(Portee portee, Guid clientId, CancellationToken ct)
    {
        var client = await Clients(db.Clients.AsNoTracking(), portee)
            .Include(c => c.Comptes).Include(c => c.Acces).Include(c => c.Conseiller)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new NotFoundException("Client", clientId);

        var resume = (await resumeur.ResumerAsync([client.Id], ct))[client.Id];
        var comptes = client.Comptes.OrderBy(c => c.DateOuverture).ThenBy(c => c.NumeroCompte).ToList();
        var operations = await OperationsAsync(comptes.Select(c => c.Id).ToList(), 10, ct);

        return new FicheClientDto
        {
            Client = resume,
            ClientDepuis = Iso(Jour(client.DateCreation)),
            IdentiteVerifieeLe = client.IdentiteVerifieeLe is { } v ? Iso(Jour(v)) : null,
            Rccm = client.Rccm,
            Comptes = comptes.Select(c => new CompteClientDto
            {
                Id = c.Id, Numero = c.NumeroCompte, Intitule = c.Intitule, Type = c.Type, Solde = c.Solde, Statut = Statut(c.Bloque),
                OuvertLe = Iso(Jour(c.DateOuverture)), DepotInitialAttendu = c.DepotInitialAttendu
            }).ToList(),
            Operations = operations,
            Acces = VersAcces(client.Acces),
            Coordonnees = new CoordonneesClientDto
            {
                Telephone = client.Telephone, Email = client.Email, Adresse = client.Adresse,
                DateNaissance = client.DateNaissance is { } n ? Iso(n) : null
            },
            ConseillerReferent = client.Conseiller?.Nom ?? string.Empty,
            Journal = await JournalAsync(client.Id, ct)
        };
    }

    public static AccesEnLigneClientDto VersAcces(AccesEnLigne? acces) => acces is null
        ? new AccesEnLigneClientDto { Etat = EtatAccesClient.SansAcces }
        : new AccesEnLigneClientDto
        {
            Etat = acces.Etat == EtatAcces.Actif ? EtatAccesClient.Actif : EtatAccesClient.Gele,
            ActiveLe = Iso(Jour(acces.ActiveLe)),
            DerniereConnexion = acces.DerniereConnexion is { } d ? Utc(d) : null,
            DoubleAuthentification = acces.DoubleAuthentification
        };

    /// <summary>Opérations exécutées ou validées touchant les comptes donnés, les plus récentes d'abord (un virement interne compte deux fois).</summary>
    private async Task<List<OperationClientDto>> OperationsAsync(IReadOnlyCollection<Guid> comptesIds, int limite, CancellationToken ct)
    {
        if (comptesIds.Count == 0) return [];
        var lignes = await db.Transactions.AsNoTracking()
            .Where(t => (t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee)
                        && (comptesIds.Contains(t.CompteSourceId)
                            || (t.CompteDestinationId != null && comptesIds.Contains(t.CompteDestinationId.Value))))
            .OrderByDescending(t => t.DateOperation).Take(limite)
            .Select(t => new
            {
                t.Libelle, t.Type, t.Montant, t.Statut, t.DateOperation, t.DecideLe, t.CompteSourceId, t.CompteDestinationId,
                Source = t.CompteSource!.NumeroCompte,
                Destination = t.CompteDestination == null ? null : t.CompteDestination.NumeroCompte
            })
            .ToListAsync(ct);

        var resultat = new List<OperationClientDto>();
        foreach (var l in lignes)
        {
            var date = Utc(l.Statut == StatutTransaction.Validee ? l.DecideLe ?? l.DateOperation : l.DateOperation);
            if (comptesIds.Contains(l.CompteSourceId))
                resultat.Add(new OperationClientDto
                {
                    Libelle = l.Libelle, Date = date, Compte = l.Source, Montant = l.Montant,
                    Sens = l.Type == TypeTransaction.Depot ? SensMouvement.Credit : SensMouvement.Debit
                });
            if (l.CompteDestinationId is { } dest && l.Destination is not null && comptesIds.Contains(dest))
                resultat.Add(new OperationClientDto { Libelle = l.Libelle, Date = date, Compte = l.Destination, Montant = l.Montant, Sens = SensMouvement.Credit });
        }
        return resultat.OrderByDescending(o => o.Date).Take(limite).ToList();
    }

    [GeneratedRegex(@"\(champs=([^)]*)\)")]
    private static partial Regex ChampsChanges();

    /// <summary>Journal de la fiche : actions réussies portant ce client, les plus récentes d'abord ; les consultations répétées d'un même employé sont regroupées par quart d'heure.</summary>
    private async Task<List<EvenementFicheDto>> JournalAsync(Guid clientId, CancellationToken ct)
    {
        var entrees = await db.JournauxAudit.AsNoTracking()
            .Where(j => j.ClientId == clientId && j.Resultat.StartsWith("2"))
            .OrderByDescending(j => j.Horodatage).Take(300)
            .Select(j => new { j.Horodatage, j.Action, j.Libelle, j.Sensible, j.Ressource, j.EmployeId })
            .ToListAsync(ct);

        var auteursIds = entrees.Where(e => e.EmployeId is not null).Select(e => e.EmployeId!.Value).Distinct().ToList();
        var logins = await db.Employes.AsNoTracking().Where(e => auteursIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Login, ct);

        var evenements = new List<EvenementFicheDto>();
        var dernieresConsultations = new Dictionary<(Guid?, string), DateTime>();
        foreach (var e in entrees) // plus récentes d'abord : une consultation est écartée si une plus récente du même employé est à moins d'un quart d'heure
        {
            if (e.Action.StartsWith("GET "))
            {
                var cle = (e.EmployeId, e.Action);
                if (dernieresConsultations.TryGetValue(cle, out var plusRecente) && plusRecente - e.Horodatage <= FenetreConsultations) continue;
                dernieresConsultations[cle] = e.Horodatage;
            }
            var action = e.Libelle;
            if (ChampsChanges().Match(e.Ressource) is { Success: true } m && m.Groups[1].Value.Length > 0)
                action += $" ({m.Groups[1].Value})";
            evenements.Add(new EvenementFicheDto
            {
                Quand = Utc(e.Horodatage),
                Auteur = e.EmployeId is { } a && logins.TryGetValue(a, out var login) ? login : "inconnu",
                Action = action, Sensible = e.Sensible
            });
            if (evenements.Count == JournalMax) break;
        }
        return evenements;
    }

    // ---------- Comptes ----------

    public async Task<PortefeuilleComptesDto> ListerComptesAsync(
        Portee portee, TypeCompte? type, StatutCompteConseil? statut, string? q, int page, int taille, CancellationToken ct)
    {
        var tous = Comptes(db.Comptes.AsNoTracking(), portee);
        var resume = new ResumeComptesDto
        {
            Comptes = await tous.CountAsync(ct),
            Encours = await tous.SumAsync(c => (decimal?)c.Solde, ct) ?? 0m,
            Courants = await tous.CountAsync(c => c.Type == TypeCompte.Courant, ct),
            Epargnes = await tous.CountAsync(c => c.Type == TypeCompte.Epargne, ct),
            Professionnels = await tous.CountAsync(c => c.Type == TypeCompte.Professionnel, ct),
            Bloques = await tous.CountAsync(c => c.Bloque, ct)
        };

        var requete = tous;
        if (type is { } t) requete = requete.Where(c => c.Type == t);
        if (statut == StatutCompteConseil.Actif) requete = requete.Where(c => !c.Bloque);
        else if (statut == StatutCompteConseil.Bloque) requete = requete.Where(c => c.Bloque);
        else if (statut == StatutCompteConseil.Cloture) requete = requete.Where(_ => false); // aucune clôture côté API
        if (Texte.PourRecherche(q) is { Length: > 0 } recherche)
            requete = requete.Where(c => c.NumeroCompte.ToLower().Contains(recherche)
                                         || c.Client!.NomRecherche.Contains(recherche)
                                         || c.Client.NumeroClient.ToLower().Contains(recherche));

        var total = await requete.CountAsync(ct);
        var (pageRetenue, tailleRetenue) = Paginer(page, taille, total);
        var lignes = await requete.OrderByDescending(c => c.DateOuverture).ThenBy(c => c.NumeroCompte)
            .Skip((pageRetenue - 1) * tailleRetenue).Take(tailleRetenue)
            .Select(c => new LigneCompte(c.Id, c.NumeroCompte, c.Intitule, c.Type, c.Solde, c.Bloque, c.DateOuverture, c.ClientId,
                c.Client!.Prenom, c.Client.Nom, c.Client.Type, c.Client.NumeroClient))
            .ToListAsync(ct);

        return new PortefeuilleComptesDto
        {
            Resume = resume,
            Comptes = await VersResumesAsync(lignes, ct),
            Total = total, Page = pageRetenue, Taille = tailleRetenue
        };
    }

    public async Task<DetailCompteDto> LireCompteAsync(Portee portee, string numero, CancellationToken ct)
    {
        numero = numero.Trim();
        var ligne = await Comptes(db.Comptes.AsNoTracking(), portee)
            .Where(c => c.NumeroCompte == numero)
            .Select(c => new LigneCompte(c.Id, c.NumeroCompte, c.Intitule, c.Type, c.Solde, c.Bloque, c.DateOuverture, c.ClientId,
                c.Client!.Prenom, c.Client.Nom, c.Client.Type, c.Client.NumeroClient))
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Compte", numero);

        return new DetailCompteDto
        {
            Compte = (await VersResumesAsync([ligne], ct))[0],
            Titulaire = (await resumeur.ResumerAsync([ligne.ClientId], ct))[ligne.ClientId],
            Operations = await OperationsAsync([ligne.Id], 20, ct)
        };
    }

    private sealed record LigneCompte(
        Guid Id, string Numero, string Intitule, TypeCompte Type, decimal Solde, bool Bloque, DateTime Ouvert, Guid ClientId,
        string Prenom, string Nom, TypeClient TypeClient, string NumeroClient);

    private async Task<List<CompteResumeDto>> VersResumesAsync(IReadOnlyList<LigneCompte> lignes, CancellationToken ct)
    {
        var ids = lignes.Select(l => l.Id).ToList();
        // Statuts comparés un à un (pas de tableau d'énumérations converties en texte en paramètre SQL).
        var sorties = await db.Transactions.AsNoTracking()
            .Where(t => (t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee) && ids.Contains(t.CompteSourceId))
            .GroupBy(t => t.CompteSourceId).Select(g => new { Id = g.Key, Date = g.Max(t => t.DateOperation) }).ToListAsync(ct);
        var entrees = await db.Transactions.AsNoTracking()
            .Where(t => (t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee) && t.CompteDestinationId != null && ids.Contains(t.CompteDestinationId.Value))
            .GroupBy(t => t.CompteDestinationId!.Value).Select(g => new { Id = g.Key, Date = g.Max(t => t.DateOperation) }).ToListAsync(ct);
        var derniere = sorties.Concat(entrees).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => Utc(g.Max(x => x.Date)));

        return lignes.Select(l => new CompteResumeDto
        {
            Id = l.Id, Numero = l.Numero, Intitule = l.Intitule, Type = l.Type, Solde = l.Solde, Statut = Statut(l.Bloque),
            OuvertLe = Iso(Jour(l.Ouvert)), ClientId = l.ClientId,
            Titulaire = l.TypeClient == TypeClient.Professionnel || string.IsNullOrWhiteSpace(l.Prenom) ? l.Nom : $"{l.Prenom} {l.Nom}",
            NumeroClient = l.NumeroClient,
            DerniereOperation = derniere.TryGetValue(l.Id, out var d) ? d : null
        }).ToList();
    }

    // ---------- Accès en ligne : lecture ----------

    public async Task<PortefeuilleAccesDto> ListerAccesAsync(
        Portee portee, FiltreAcces filtre, string? q, int page, int taille, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        var base_ = db.AccesEnLigne.AsNoTracking().Where(a => tous || a.Client!.ConseillerId == conseiller);

        var etat = filtre == FiltreAcces.Geles ? EtatAcces.Gele : EtatAcces.Actif;
        var requete = base_.Where(a => a.Etat == etat);
        if (Texte.PourRecherche(q) is { Length: > 0 } recherche)
            requete = requete.Where(a => a.Client!.NomRecherche.Contains(recherche) || a.Client.NumeroClient.ToLower().Contains(recherche));

        var total = await requete.CountAsync(ct);
        var (pageRetenue, tailleRetenue) = Paginer(page, taille, total);
        var acces = await requete.OrderBy(a => a.Client!.NomRecherche).ThenBy(a => a.Client!.NumeroClient)
            .Skip((pageRetenue - 1) * tailleRetenue).Take(tailleRetenue)
            .Select(a => new { a.ClientId, a.DerniereConnexion, a.DoubleAuthentification })
            .ToListAsync(ct);

        var demandes = await db.DemandesAcces.AsNoTracking()
            .Where(d => d.Statut == StatutDemandeAcces.EnAttente && (tous || d.Client!.ConseillerId == conseiller))
            .OrderBy(d => d.RecueLe).Take(DemandesMax)
            .Select(d => new { d.Id, d.ClientId, d.RecueLe, d.Canal, d.IdentiteVerifiee })
            .ToListAsync(ct);

        var resumes = await resumeur.ResumerAsync(acces.Select(a => a.ClientId).Concat(demandes.Select(d => d.ClientId)).Distinct().ToList(), ct);

        return new PortefeuilleAccesDto
        {
            Actifs = await base_.CountAsync(a => a.Etat == EtatAcces.Actif, ct),
            Geles = await base_.CountAsync(a => a.Etat == EtatAcces.Gele, ct),
            Demandes = demandes.Select(d => new DemandeAccesDto
            {
                Id = d.Id, Client = resumes[d.ClientId], Recue = Utc(d.RecueLe), Canal = d.Canal, IdentiteVerifiee = d.IdentiteVerifiee
            }).ToList(),
            Acces = acces.Select(a => new AccesResumeDto
            {
                Client = resumes[a.ClientId],
                DerniereConnexion = a.DerniereConnexion is { } c ? Utc(c) : null,
                DoubleAuthentification = a.DoubleAuthentification
            }).ToList(),
            Total = total, Page = pageRetenue, Taille = tailleRetenue
        };
    }

    // ---------- Accès en ligne : actions ----------

    private async Task<Client> ChargerClientAsync(Portee portee, Guid clientId, CancellationToken ct) =>
        await Clients(db.Clients, portee).Include(c => c.Acces).FirstOrDefaultAsync(c => c.Id == clientId, ct)
        ?? throw new NotFoundException("Client", clientId);

    public Task<AccesEnLigneClientDto> GelerAsync(Portee portee, Guid clientId, CancellationToken ct) =>
        ChangerEtatAsync(portee, clientId, EtatAcces.Gele, ct);

    public Task<AccesEnLigneClientDto> ReactiverAsync(Portee portee, Guid clientId, CancellationToken ct) =>
        ChangerEtatAsync(portee, clientId, EtatAcces.Actif, ct);

    private async Task<AccesEnLigneClientDto> ChangerEtatAsync(Portee portee, Guid clientId, EtatAcces cible, CancellationToken ct)
    {
        var client = await ChargerClientAsync(portee, clientId, ct);
        var acces = client.Acces ?? throw new ConflitMetierException(CodeAccesInexistant, "Ce client n'a pas d'accès en ligne.");
        if (cible == EtatAcces.Actif) VerifierActif(client);
        if (acces.Etat == cible)
            throw cible == EtatAcces.Gele
                ? new ConflitMetierException(CodeAccesDejaGele, "L'accès en ligne de ce client est déjà gelé.")
                : new ConflitMetierException(CodeAccesDejaActif, "L'accès en ligne de ce client est déjà actif.");
        acces.Etat = cible;
        await db.SaveChangesAsync(ct);
        return VersAcces(acces);
    }

    public async Task<NouveauCodeEnvoyeDto> EnvoyerNouveauCodeAsync(Portee portee, Guid clientId, CancellationToken ct)
    {
        var client = await ChargerClientAsync(portee, clientId, ct);
        var acces = client.Acces;
        if (acces is null || acces.Etat != EtatAcces.Actif)
            throw new ConflitMetierException(CodeAccesNonActif, "Un nouveau code ne peut être envoyé que pour un accès en ligne actif.");
        VerifierActif(client);
        VerifierCourriel(client);

        var code = TirerCode(acces, client.Id, Maintenant());
        await db.SaveChangesAsync(ct);
        await courriels.EnvoyerAsync(client.Email.Trim(), SujetCode, MessageCode(code), ct);
        return new NouveauCodeEnvoyeDto { EnvoyeLe = Utc(acces.CodeEnvoyeLe!.Value), Courriel = Texte.MasquerCourriel(client.Email) };
    }

    /// <summary>Tire un code à 6 chiffres et n'en garde que l'empreinte (l'ancien code cesse de fonctionner) ; l'appelant enregistre, puis envoie.</summary>
    private string TirerCode(AccesEnLigne acces, Guid clientId, DateTime maintenant)
    {
        var code = Generateur.Chiffres(6);
        acces.CodeEmpreinte = empreintes.Calculer($"ACCES:{clientId:N}:{code}");
        acces.CodeEnvoyeLe = maintenant;
        return code;
    }

    /// <summary>Un client inactif n'obtient aucun accès en ligne, même si la demande date d'avant sa désactivation. Le gel reste possible.</summary>
    private static void VerifierActif(Client client)
    {
        if (!client.Actif)
            throw new DomainException("Ce client est inactif : aucun accès en ligne ne peut lui être ouvert.", CodeClientInactif);
    }

    private static string MessageCode(string code) => $"StarBank : votre code d'activation est {code}. Ne le communiquez à personne.";

    private void VerifierCourriel(Client client)
    {
        if (string.IsNullOrWhiteSpace(client.Email))
            throw new DomainException("Ce client n'a pas d'adresse e-mail pour recevoir le code.", CodeCourrielManquant);
        if (client.CourrielModifieLe is { } modifie && Maintenant() < modifie + DelaiCodeApresChangementCourriel)
        {
            var possible = DateTime.SpecifyKind(modifie + DelaiCodeApresChangementCourriel, DateTimeKind.Utc).Add(Agence.DecalageUtc)
                .ToString("dd/MM/yyyy 'à' HH'h'mm", CultureInfo.InvariantCulture);
            throw new DomainException(
                $"Adresse e-mail modifiée il y a moins de 24 h : aucun code n'est envoyé avant le {possible}. L'ancienne adresse a été avertie du changement.",
                CodeCourrielRecent);
        }
    }

    public async Task<DemandeAccesCreeeDto> CreerDemandeAsync(Portee portee, Guid clientId, CancellationToken ct)
    {
        var client = await ChargerClientAsync(portee, clientId, ct);
        VerifierActif(client);
        if (client.Acces is not null)
            throw new ConflitMetierException(CodeAccesExistant, "Ce client a déjà un accès en ligne.");
        if (await db.DemandesAcces.AnyAsync(d => d.ClientId == clientId && d.Statut == StatutDemandeAcces.EnAttente, ct))
            throw new ConflitMetierException(CodeDemandeEnCours, "Une demande d'accès en ligne est déjà en attente pour ce client.");

        var demande = new DemandeAccesEnLigne
        {
            ClientId = client.Id, RecueLe = Maintenant(), Canal = CanalAgence, IdentiteVerifiee = client.IdentiteVerifieeLe is not null
        };
        db.DemandesAcces.Add(demande);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException)
        {
            // Deux demandes simultanées : l'index unique (une demande en attente par client) a refusé la seconde.
            db.DemandesAcces.Entry(demande).State = EntityState.Detached;
            throw new ConflitMetierException(CodeDemandeEnCours, "Une demande d'accès en ligne est déjà en attente pour ce client.");
        }
        return new DemandeAccesCreeeDto
        {
            Id = demande.Id, ClientId = client.Id, Recue = Utc(demande.RecueLe), Canal = demande.Canal,
            IdentiteVerifiee = demande.IdentiteVerifiee, Statut = demande.Statut
        };
    }

    /// <summary>Active (accès créé, code envoyé par e-mail) ou refuse une demande en attente ; le motif va à l'audit, pas en base du code.</summary>
    public async Task<DemandeTraiteeDto> TraiterDemandeAsync(Portee portee, Guid demandeId, bool activer, string motif, Guid employeId, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        var demande = await db.DemandesAcces.Include(d => d.Client).ThenInclude(c => c!.Acces)
            .FirstOrDefaultAsync(d => d.Id == demandeId && (tous || d.Client!.ConseillerId == conseiller), ct)
            ?? throw new NotFoundException("Demande d'accès", demandeId);
        if (demande.Statut != StatutDemandeAcces.EnAttente)
            throw new ConflitMetierException(CodeDemandeDejaTraitee, "Cette demande d'accès en ligne a déjà été traitée.");

        var maintenant = Maintenant();
        var client = demande.Client!;
        AccesEnLigne? acces = null;
        if (activer)
        {
            if (client.Acces is not null)
                throw new ConflitMetierException(CodeAccesExistant, "Ce client a déjà un accès en ligne.");
            VerifierActif(client);
            VerifierCourriel(client);
            acces = new AccesEnLigne { ClientId = client.Id, Etat = EtatAcces.Actif, ActiveLe = maintenant };
            db.AccesEnLigne.Add(acces);
        }

        demande.Traiter(activer ? StatutDemandeAcces.Activee : StatutDemandeAcces.Refusee, employeId, maintenant, motif.Trim());
        var code = acces is null ? null : TirerCode(acces, client.Id, maintenant);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException && acces is not null)
        {
            // Accès créé entre-temps pour ce client (index unique sur ClientId) : rien n'est enregistré, aucun code ne part.
            throw new ConflitMetierException(CodeAccesExistant, "Ce client a déjà un accès en ligne.");
        }
        if (code is not null) await courriels.EnvoyerAsync(client.Email.Trim(), SujetCode, MessageCode(code), ct);

        return new DemandeTraiteeDto { Id = demande.Id, ClientId = client.Id, Statut = demande.Statut, TraiteeLe = Utc(maintenant) };
    }
}
