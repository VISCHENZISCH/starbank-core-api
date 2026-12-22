using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Audit;
using StarBank.Application.Common;
using StarBank.Application.Comptes;
using StarBank.Application.Employes;
using StarBank.Application.Sessions;
using StarBank.Application.Transactions;
using StarBank.Domain.Common;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Administration;

public class AdministrationService(IStarBankDbContext db, TimeProvider horloge, SessionService sessions)
{
    public const int TailleMax = 200;
    public const int ExportJoursMax = 366;

    // Valeurs écrites par le middleware d'audit pour la route de connexion.
    private const string ActionConnexion = "POST api/auth/connexion";
    private const string PrefixeLogin = "/api/auth/connexion (login=";

    // ---------- 1. Statistiques ----------

    public async Task<StatistiquesDto> StatistiquesAsync(CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var depuis = maintenant.AddHours(-24);
        // « Aujourd'hui » est le jour de l'agence (UTC+1 fixe) : l'instant UTC de son minuit, pas celui de minuit UTC.
        var minuit = (maintenant + Agence.DecalageUtc).Date - Agence.DecalageUtc;

        var roles = await db.Employes.GroupBy(e => e.Role)
            .Select(g => new StatRoleDto { Nom = g.Key, Total = g.Count(), Actifs = g.Count(e => e.Actif) })
            .ToListAsync(ct);

        var devises = await db.Comptes.GroupBy(c => c.Devise)
            .Select(g => new StatDeviseDto { Code = g.Key, Comptes = g.Count(), Encours = g.Sum(c => c.Solde) })
            .ToListAsync(ct);

        var statuts = await db.Transactions.GroupBy(t => t.Statut)
            .Select(g => new { Statut = g.Key, Nombre = g.Count() })
            .ToDictionaryAsync(x => x.Statut, x => x.Nombre, ct);

        var audit = await db.JournauxAudit.Where(j => j.Horodatage >= depuis)
            .GroupBy(j => new { Connexion = j.Action == ActionConnexion, j.Resultat })
            .Select(g => new { g.Key.Connexion, g.Key.Resultat, Nombre = g.Count() })
            .ToListAsync(ct);
        int Compter(Func<bool, string, bool> filtre) =>
            audit.Where(a => filtre(a.Connexion, a.Resultat)).Sum(a => a.Nombre);

        return new StatistiquesDto
        {
            GenereLe = maintenant,
            Employes = new StatsEmployesDto
            {
                Total = roles.Sum(r => r.Total),
                Actifs = roles.Sum(r => r.Actifs),
                MotDePasseProvisoire = await db.Employes.CountAsync(e => e.Actif && e.DoitChangerMotDePasse, ct),
                ParRole = roles.OrderBy(r => r.Nom).ToList()
            },
            Clients = new StatsClientsDto
            {
                Total = await db.Clients.CountAsync(ct),
                Actifs = await db.Clients.CountAsync(c => c.Actif, ct)
            },
            Comptes = new StatsComptesDto
            {
                Total = devises.Sum(d => d.Comptes),
                Bloques = await db.Comptes.CountAsync(c => c.Bloque, ct),
                ParDevise = devises.OrderBy(d => d.Code).ToList()
            },
            Transactions = new StatsTransactionsDto
            {
                EnAttente = statuts.GetValueOrDefault(StatutTransaction.EnAttente),
                Validees = statuts.GetValueOrDefault(StatutTransaction.Validee),
                Rejetees = statuts.GetValueOrDefault(StatutTransaction.Rejetee),
                Executees = statuts.GetValueOrDefault(StatutTransaction.Executee),
                SaisiesAujourdhui = await db.Transactions.CountAsync(t => t.DateOperation >= minuit, ct)
            },
            SessionsOuvertes = await sessions.CompterOuvertesAsync(ct),
            Securite24h = new StatsSecuriteDto
            {
                Depuis = depuis,
                ConnexionsReussies = Compter((cx, r) => cx && r == "200"),
                ConnexionsEchouees = Compter((cx, r) => cx && r == "401"),
                JetonsRefuses = Compter((cx, r) => !cx && r == "401"),
                AccesInterdits = Compter((_, r) => r == "403"),
                LimitesAtteintes = Compter((_, r) => r == "429"),
                ErreursServeur = Compter((_, r) => r.StartsWith('5'))
            }
        };
    }

    // ---------- 2. Transactions ----------

    public async Task<TransactionPageDto> RechercherTransactionsAsync(FiltreTransactions f, CancellationToken ct)
    {
        var (page, taille) = Pagination(f.Page, f.Taille);
        var q = db.Transactions.AsNoTracking();
        if (f.Statut is not null) q = q.Where(t => t.Statut == f.Statut);
        if (f.Type is not null) q = q.Where(t => t.Type == f.Type);
        if (f.EmployeId is not null) q = q.Where(t => t.EmployeId == f.EmployeId);
        if (f.CompteId is not null) q = q.Where(t => t.CompteSourceId == f.CompteId || t.CompteDestinationId == f.CompteId);
        if (f.Depuis is not null) q = q.Where(t => t.DateOperation >= f.Depuis.Value.UtcDateTime);
        if (f.Jusqua is not null) q = q.Where(t => t.DateOperation <= f.Jusqua.Value.UtcDateTime);
        if (f.MontantMin is not null) q = q.Where(t => t.Montant >= f.MontantMin);
        if (f.MontantMax is not null) q = q.Where(t => t.Montant <= f.MontantMax);

        var total = await q.CountAsync(ct);
        var elements = await q.OrderByDescending(t => t.DateOperation)
            .Skip((page - 1) * taille).Take(taille).ToListAsync(ct);
        return new TransactionPageDto
        {
            Total = total, Page = page, Taille = taille,
            Elements = elements.Select(TransactionDto.From).ToList()
        };
    }

    // ---------- 3. Comptes ----------

    public async Task<ComptePageDto> RechercherComptesAsync(FiltreComptes f, CancellationToken ct)
    {
        var (page, taille) = Pagination(f.Page, f.Taille);
        var q = db.Comptes.AsNoTracking();
        if (f.Bloque is not null) q = q.Where(c => c.Bloque == f.Bloque);
        if (f.Type is not null) q = q.Where(c => c.Type == f.Type);
        if (!string.IsNullOrWhiteSpace(f.Devise)) q = q.Where(c => c.Devise == f.Devise.ToUpperInvariant());
        if (f.ClientId is not null) q = q.Where(c => c.ClientId == f.ClientId);
        if (f.SoldeMin is not null) q = q.Where(c => c.Solde >= f.SoldeMin);
        if (f.SoldeMax is not null) q = q.Where(c => c.Solde <= f.SoldeMax);

        var total = await q.CountAsync(ct);
        var elements = await q.OrderBy(c => c.NumeroCompte)
            .Skip((page - 1) * taille).Take(taille).ToListAsync(ct);
        return new ComptePageDto
        {
            Total = total, Page = page, Taille = taille,
            Elements = elements.Select(CompteDto.From).ToList()
        };
    }

    // ---------- 4. Échecs de connexion ----------

    public async Task<EchecsConnexionDto> EchecsConnexionAsync(DateTimeOffset? depuis, int seuil, CancellationToken ct)
    {
        var debut = depuis?.UtcDateTime ?? horloge.GetUtcNow().UtcDateTime.AddHours(-24);
        seuil = Math.Max(seuil, 1);
        var tentatives = db.JournauxAudit.Where(j =>
            j.Action == ActionConnexion && j.Horodatage >= debut && (j.Resultat == "401" || j.Resultat == "429"));

        // Le login tenté est dans la ressource : « /api/auth/connexion (login=xxx) ».
        var parRessource = await tentatives.Where(j => j.Resultat == "401")
            .GroupBy(j => j.Ressource)
            .Select(g => new { Ressource = g.Key, Echecs = g.Count(), Derniere = g.Max(j => j.Horodatage) })
            .Where(x => x.Echecs >= seuil)
            .OrderByDescending(x => x.Echecs).Take(100)
            .ToListAsync(ct);

        var parLogin = parRessource
            .Where(x => x.Ressource.StartsWith(PrefixeLogin) && x.Ressource.EndsWith(')'))
            .Select(x => new EchecLoginDto
            {
                Login = x.Ressource[PrefixeLogin.Length..^1],
                Echecs = x.Echecs,
                DerniereTentative = x.Derniere
            })
            .ToList();
        var logins = parLogin.Select(l => l.Login).ToList();
        var existants = (await db.Employes.Where(e => logins.Contains(e.Login)).Select(e => e.Login).ToListAsync(ct))
            .ToHashSet();
        parLogin.ForEach(l => l.LoginExistant = existants.Contains(l.Login));

        var parIp = await tentatives.GroupBy(j => j.AdresseIp)
            .Select(g => new EchecAdresseIpDto
            {
                AdresseIp = g.Key,
                Echecs = g.Count(j => j.Resultat == "401"),
                Bloquees = g.Count(j => j.Resultat == "429"),
                LoginsDistincts = g.Where(j => j.Resultat == "401").Select(j => j.Ressource).Distinct().Count(),
                DerniereTentative = g.Max(j => j.Horodatage)
            })
            .Where(x => x.Echecs + x.Bloquees >= seuil)
            .OrderByDescending(x => x.Echecs + x.Bloquees).Take(100)
            .ToListAsync(ct);

        return new EchecsConnexionDto
        {
            Depuis = debut,
            TotalEchecs = await tentatives.CountAsync(j => j.Resultat == "401", ct),
            TotalBloquees = await tentatives.CountAsync(j => j.Resultat == "429", ct),
            ParLogin = parLogin,
            ParAdresseIp = parIp
        };
    }

    // ---------- 5. Révocation des sessions ----------

    public async Task<EmployeDto> RevoquerSessionsAsync(Guid employeId, CancellationToken ct)
    {
        var employe = await db.Employes.FirstOrDefaultAsync(e => e.Id == employeId, ct)
            ?? throw new NotFoundException("Employé", employeId);
        employe.VersionJeton++;
        await SessionService.FermerDeEmployeAsync(db, employeId, FermetureSession.Revocation, horloge.GetUtcNow().UtcDateTime, ct);
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(employe);
    }

    // ---------- 6. Export du journal d'audit ----------

    /// <summary>Longueur maximale du texte recherché dans un export filtré.</summary>
    public const int ExportRechercheMax = 200;

    /// <summary>
    /// Valide la période et les filtres puis renvoie un flux (lu au fil de l'écriture, sans tout charger en mémoire).
    /// <paramref name="filtres"/> décrit les filtres appliqués (« q=…;sensible=true;famille=refus »), null pour un export complet :
    /// il est écrit dans le fichier et compté dans l'empreinte, pour qu'un export filtré ne passe jamais pour un export complet.
    /// </summary>
    public IAsyncEnumerable<JournalAuditDto> ExporterAudit(DateTimeOffset depuis, DateTimeOffset? jusqua, string? q, bool? sensible, string? famille,
        out DateTime debut, out DateTime fin, out string? filtres)
    {
        debut = depuis.UtcDateTime;
        fin = jusqua?.UtcDateTime ?? horloge.GetUtcNow().UtcDateTime;
        if (fin < debut)
            throw new DomainException("La date de fin précède la date de début.");
        if ((fin - debut).TotalDays > ExportJoursMax)
            throw new DomainException($"Période trop longue : {ExportJoursMax} jours maximum par export.");
        if (q is { Length: > ExportRechercheMax })
            throw new DomainException($"Texte recherché trop long : {ExportRechercheMax} caractères maximum.");
        var familleRetenue = string.IsNullOrWhiteSpace(famille) ? null : famille.Trim();
        if (familleRetenue is not null && !string.Equals(familleRetenue, AuditService.FamilleRefus, StringComparison.OrdinalIgnoreCase))
            throw new DomainException($"Famille inconnue : seule « {AuditService.FamilleRefus} » est admise.");

        var d = debut; var f = fin;
        // Mêmes filtres que la consultation du journal (q, sensible, famille) : l'export contient ce que l'administrateur voit.
        var requete = db.JournauxAudit.AsNoTracking().Where(j => j.Horodatage >= d && j.Horodatage <= f);
        var description = new List<string>();
        if (Texte.PourRecherche(q) is { Length: > 0 } recherche)
        {
            requete = requete.Where(j => j.Recherche.Contains(recherche));
            description.Add("q=" + q!.Trim());
        }
        if (sensible == true)
        {
            requete = requete.Where(j => j.Sensible);
            description.Add("sensible=true");
        }
        if (familleRetenue is not null)
        {
            requete = requete.Where(j => j.Resultat.StartsWith("4") || j.Resultat.StartsWith("5"));
            description.Add("famille=" + AuditService.FamilleRefus);
        }
        filtres = description.Count == 0 ? null : string.Join(';', description);
        return requete
            .OrderBy(j => j.Horodatage)
            .Select(j => new JournalAuditDto
            {
                Id = j.Id, Horodatage = j.Horodatage, EmployeId = j.EmployeId,
                Login = j.Employe != null ? j.Employe.Login : null,
                Action = j.Action, Ressource = j.Ressource, AdresseIp = j.AdresseIp, Resultat = j.Resultat,
                Libelle = j.Libelle, Sensible = j.Sensible
            })
            .AsAsyncEnumerable();
    }

    /// <summary>
    /// Compare une empreinte recalculée à celle du fichier et à celle enregistrée au journal lors de l'export.
    /// HMAC-SHA256 (exports actuels) : une empreinte juste prouve à elle seule que l'API a produit ce contenu, car la clé
    /// n'est ni en base ni dans le fichier ; le journal le confirme, et son absence signale un journal touché.
    /// SHA-256 (exports d'avant la clé) : n'importe qui peut recalculer l'empreinte, seul le journal en base fait foi.
    /// </summary>
    public async Task<VerificationExportDto> VerifierExportAsync(
        string? empreinteFichier, string empreinteRecalculee, string algorithme, int nombreEntrees, CancellationToken ct,
        string? filtres = null)
    {
        var hmac = algorithme == EmpreinteExport.AlgorithmeHmac;
        var marque = EmpreinteExport.Marque(algorithme) + empreinteRecalculee;
        var export = await db.JournauxAudit.AsNoTracking()
            .Where(j => j.Action == "GET api/admin/audit/export" && j.Resultat == "200" && j.Ressource.Contains(marque))
            .OrderBy(j => j.Horodatage)
            .Select(j => new { j.Horodatage, Login = j.Employe != null ? j.Employe.Login : null })
            .FirstOrDefaultAsync(ct);

        var intact = empreinteFichier is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(empreinteFichier.ToLowerInvariant()), Encoding.ASCII.GetBytes(empreinteRecalculee));
        var verdict = hmac ? (intact, export is not null) switch
        {
            (true, true) => "Authentique : empreinte HMAC valide (seule l'API détient la clé) et export enregistré au journal d'audit.",
            (true, false) => "Authentique : empreinte HMAC valide (seule l'API détient la clé), mais l'export manque au journal d'audit : le journal a pu être modifié.",
            (false, true) => "Empreinte du fichier altérée, mais le contenu correspond à un export enregistré.",
            (false, false) => "Altéré : le contenu ne correspond ni à l'empreinte du fichier ni à aucun export de StarBank."
        } : (intact, export is not null) switch
        {
            (true, true) => "Authentique : contenu intact et export enregistré au journal d'audit (ancien format SHA-256 : seul le journal en base fait foi).",
            (true, false) => "Non reconnu : l'empreinte du fichier est cohérente, mais aucun export de StarBank ne la porte. Le fichier a pu être fabriqué ou modifié puis ré-empreinté.",
            (false, true) => "Empreinte du fichier altérée, mais le contenu correspond à un export enregistré.",
            (false, false) => "Altéré : le contenu ne correspond ni à l'empreinte du fichier ni à aucun export enregistré."
        };

        return new VerificationExportDto
        {
            Authentique = intact && (hmac || export is not null),
            Verdict = verdict,
            ContenuIntact = intact,
            EnregistreAuJournal = export is not null,
            EmpreinteFichier = empreinteFichier,
            EmpreinteRecalculee = empreinteRecalculee,
            NombreEntrees = nombreEntrees,
            ExporteLe = export?.Horodatage,
            ExportePar = export?.Login,
            Filtres = string.IsNullOrEmpty(filtres) ? null : filtres,
            Algorithme = algorithme
        };
    }

    private static (int Page, int Taille) Pagination(int page, int taille) =>
        (Math.Max(page, 1), Math.Clamp(taille, 1, TailleMax));
}
