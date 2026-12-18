using System.Globalization;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Supervision de démonstration : 30 jours de journal d'audit toujours identiques (graine fixe, heures relatives au démarrage,
/// jours ouvrés de 7 h 30 à 19 h), quelques incidents récents (échecs de connexion, accès interdit, limite atteinte),
/// six sessions ouvertes et les statistiques de l'API Core. Les chiffres de sécurité sont calculés sur ce journal.
/// ApiCore:Demo:EtatClients = « erreur » simule une panne ; « vide » : journal et sessions vides.
/// </summary>
public sealed class FakeAdministrationApi : IAdministrationApi
{
    public static Guid IdDe(int n) => Guid.Parse($"ad0a0d17-0000-4000-8000-{n:D12}");

    private readonly IOptions<DemoOptions> _demo;
    private readonly TimeProvider _horloge;
    private readonly DateTimeOffset _demarrage;
    private readonly IReadOnlyList<EntreeAudit> _journal;

    public FakeAdministrationApi(IOptions<DemoOptions> demo, TimeProvider horloge)
    {
        _demo = demo;
        _horloge = horloge;
        _demarrage = horloge.GetUtcNow();
        _journal = Generer(_demarrage);
    }

    private string? Etat => _demo.Value.EtatClients?.Trim().ToLowerInvariant();

    private void SimulerPanne()
    {
        if (Etat == "erreur")
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    private IEnumerable<EntreeAudit> Journal => Etat == "vide" ? [] : _journal;

    // ---------- Statistiques et sessions ----------

    public Task<StatistiquesAdmin> LireStatistiquesAsync(CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = _horloge.GetUtcNow();
        var jour = Journal.Where(e => e.Horodatage >= maintenant.AddHours(-24)).ToList();
        bool Connexion(EntreeAudit e) => e.Action == "POST api/auth/connexion";
        var securite = new Securite24h(
            jour.Count(e => Connexion(e) && e.Resultat == "200"),
            jour.Count(e => Connexion(e) && e.Resultat == "401"),
            jour.Count(e => !Connexion(e) && e.Resultat == "401"),
            jour.Count(e => e.Resultat == "403"),
            jour.Count(e => e.Resultat == "429"),
            jour.Count(e => e.Resultat.StartsWith('5')));
        var vide = Etat == "vide";
        return Task.FromResult(new StatistiquesAdmin(
            maintenant,
            18, 16, 2,
            [new("Guichetier", 4, 4), new("Conseiller", 6, 5), new("Comptable", 3, 3), new("RH", 2, 2), new("Administrateur", 3, 2)],
            412, 398, 587, 9,
            [new("XOF", 579, 4_128_500_000m), new("EUR", 8, 312_400m)],
            vide ? 0 : 4, 1_284, 97, vide ? 0 : jour.Count(e => e.Action == "POST api/transactions" && e.Resultat == "201"),
            securite));
    }

    private static readonly (string Login, string Role, string Ip, int OuverteIlYa, int ActifIlYa)[] Sessions =
    [
        ("guichet.01", "Guichetier", "10.10.30.31", 212, 1),
        ("conseiller.02", "Conseiller", "10.10.30.21", 248, 3),
        ("compta.01", "Comptable", "10.10.30.41", 195, 6),
        ("admin", "Administrateur", "127.0.0.1", 38, 0),
        ("conseiller.05", "Conseiller", "10.10.30.22", 131, 14),
        ("rh.01", "RH", "10.10.30.51", 96, 52),
    ];

    public Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = _horloge.GetUtcNow();
        IReadOnlyList<SessionOuverte> liste = Etat == "vide" ? [] : Sessions
            .Select(s => new SessionOuverte(s.Login, s.Role, s.Ip, maintenant.AddMinutes(-s.OuverteIlYa), maintenant.AddMinutes(-s.ActifIlYa)))
            .OrderByDescending(s => s.DerniereActivite)
            .ToList();
        return Task.FromResult(liste);
    }

    public Task<IReadOnlyList<EchecConnexion>> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct)
    {
        SimulerPanne();
        IReadOnlyList<EchecConnexion> liste = Journal
            .Where(e => e.Horodatage >= depuis && e.Action == "POST api/auth/connexion" && e.Resultat == "401")
            .GroupBy(e => (Login: LoginTente(e), e.AdresseIp))
            .Select(g => new EchecConnexion(g.Key.Login, g.Key.AdresseIp, g.Count(), g.Max(e => e.Horodatage)))
            .OrderByDescending(e => e.Echecs).ThenByDescending(e => e.Dernier)
            .ToList();
        return Task.FromResult(liste);
    }

    /// <summary>« /api/auth/connexion (login=conseiller.05) » → « conseiller.05 ».</summary>
    private static string LoginTente(EntreeAudit e)
    {
        var i = e.Ressource.IndexOf("(login=", StringComparison.Ordinal);
        return e.Login ?? (i < 0 ? "inconnu" : e.Ressource[(i + 7)..].TrimEnd(')'));
    }

    // ---------- Journal d'audit ----------

    /// <summary>Début de la période, à minuit heure de l'agence : aujourd'hui, ou les 7 / 30 derniers jours, aujourd'hui compris.</summary>
    public static DateTimeOffset DebutPeriode(PeriodeAudit p, DateTimeOffset maintenant)
    {
        var l = Format.EnAgence(maintenant);
        var minuit = new DateTimeOffset(l.Year, l.Month, l.Day, 0, 0, 0, l.Offset);
        return p switch
        {
            PeriodeAudit.Aujourdhui => minuit,
            PeriodeAudit.TrenteJours => minuit.AddDays(-29),
            _ => minuit.AddDays(-6),
        };
    }

    private List<EntreeAudit> Filtrer(RechercheAudit r, out ResumeAudit resume)
    {
        var maintenant = _horloge.GetUtcNow();
        var debut = DebutPeriode(r.Periode, maintenant);
        var periode = Journal.Where(e => e.Horodatage >= debut && e.Horodatage <= maintenant).ToList();
        resume = new ResumeAudit(periode.Count, periode.Count(ClassementAudit.EstSensible), periode.Count(ClassementAudit.EstRefus),
            periode.Select(e => e.Login).Where(l => l is not null).Distinct().Count());
        var texte = r.Texte?.Trim();
        return periode
            .Where(e => r.Filtre switch
            {
                FiltreAudit.Sensibles => ClassementAudit.EstSensible(e),
                FiltreAudit.Refuses => ClassementAudit.EstRefus(e),
                _ => true
            })
            .Where(e => string.IsNullOrEmpty(texte) || Contient(e.Login, texte) || Contient(e.Action, texte) || Contient(ClassementAudit.Libelle(e), texte)
                        || Contient(e.Ressource, texte) || Contient(e.AdresseIp, texte))
            .ToList();
    }

    public Task<PageAudit> RechercherAuditAsync(RechercheAudit r, CancellationToken ct)
    {
        SimulerPanne();
        var filtrees = Filtrer(r, out var resume);
        var taille = Math.Max(1, r.Taille);
        var pages = Math.Max(1, (int)Math.Ceiling(filtrees.Count / (double)taille));
        var page = Math.Clamp(r.Page, 1, pages);
        return Task.FromResult(new PageAudit(filtrees.Skip((page - 1) * taille).Take(taille).ToList(), filtrees.Count, page, taille, resume));
    }

    public Task<IReadOnlyList<EntreeAudit>> ExporterAuditAsync(RechercheAudit r, CancellationToken ct)
    {
        SimulerPanne();
        IReadOnlyList<EntreeAudit> liste = Filtrer(r, out _).Take(IAdministrationApi.ExportMaximum).ToList();
        return Task.FromResult(liste);
    }

    // ---------- Paramètres ----------

    public Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct)
    {
        SimulerPanne();
        IReadOnlyList<ParametreBanque> liste =
        [
            new("Opérations", "Seuil de validation (quatre yeux)", Format.Francs(1_000_000m), OrigineParametre.Manquant,
                "Au-delà, une opération du guichet attend la validation d'un comptable. L'API Core met aujourd'hui toute transaction en attente."),
            new("Opérations", "Montant minimum au guichet", Format.Francs(1_000m), OrigineParametre.Manquant, "En dessous, le dépôt ou le retrait est refusé."),
            new("Opérations", "Montant maximum au guichet", Format.Francs(50_000_000m), OrigineParametre.Manquant, "Au-delà, l'opération passe par un virement."),
            new("Opérations", "Dépôt initial minimum", Format.Francs(10_000m), OrigineParametre.Manquant, "À l'ouverture d'un compte par le conseiller."),
            new("Opérations", "Dépôt initial maximum", Format.Francs(100_000_000m), OrigineParametre.Manquant, "Au-delà, l'ouverture passe par la direction d'agence."),
            new("Opérations", "Motif d'une décision", "20 à 500 caractères", OrigineParametre.ApiCore,
                "L'API Core limite le motif d'un rejet à 500 caractères ; le minimum de 20 est vérifié par le back-office."),
            new("Journal", "Période maximale d'un export d'audit", "366 jours", OrigineParametre.ApiCore, "GET /api/admin/audit/export, du plus ancien au plus récent."),
            new("Journal", "Empreinte de l'export d'audit", "SHA-256", OrigineParametre.ApiCore,
                "Enregistrée au journal lors de l'export, vérifiable avec POST /api/admin/audit/export/verifier."),
        ];
        return Task.FromResult(liste);
    }

    private static bool Contient(string? source, string texte) =>
        source is not null && CultureInfo.InvariantCulture.CompareInfo.IndexOf(source, texte, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    // ---------- Journal de démonstration ----------

    private static readonly (string Login, string Ip)[] Employes =
    [
        ("conseiller.02", "10.10.30.21"), ("conseiller.05", "10.10.30.22"), ("guichet.01", "10.10.30.31"), ("guichet.03", "10.10.30.32"),
        ("compta.01", "10.10.30.41"), ("compta.02", "10.10.30.42"), ("rh.01", "10.10.30.51"), ("admin", "127.0.0.1"),
    ];

    /// <summary>Actions par profil, avec le code HTTP habituel.</summary>
    private static readonly Dictionary<string, (string Action, string Code)[]> ActionsParProfil = new()
    {
        ["conseiller"] = [("GET api/clients/{id:guid}", "200"), ("POST api/clients", "201"), ("POST api/comptes", "201"), ("GET api/comptes/{id:guid}/transactions", "200"), ("POST api/comptes/{id:guid}/bloquer", "200")],
        ["guichet"] = [("POST api/transactions", "201"), ("POST api/transactions", "201"), ("GET api/comptes/{id:guid}/transactions", "200")],
        ["compta"] = [("POST api/transactions/{id:guid}/valider", "200"), ("POST api/transactions/{id:guid}/valider", "200"), ("POST api/transactions/{id:guid}/rejeter", "200"), ("GET api/transactions/{id:guid}", "200")],
        ["rh"] = [("POST api/employes", "201"), ("POST api/employes/{id:guid}/desactiver", "200")],
        ["admin"] = [("GET api/admin/statistiques", "200"), ("GET api/audit", "200"), ("GET api/admin/audit/export", "200"), ("POST api/admin/employes/{id:guid}/revoquer-sessions", "200")],
    };

    private static string Ressource(string action, Random alea) =>
        "/" + action[(action.IndexOf(' ') + 1)..].Replace("{id:guid}", new Guid(alea.Next(), (short)alea.Next(), (short)alea.Next(), 8, 0, 0, 0, 0, 0, 0, (byte)alea.Next(256)).ToString());

    private static IReadOnlyList<EntreeAudit> Generer(DateTimeOffset demarrage)
    {
        var alea = new Random(20_261_218);
        var liste = new List<EntreeAudit>();
        var n = 0;
        EntreeAudit Entree(DateTimeOffset quand, string? login, string action, string ressource, string ip, string code) =>
            new(IdDe(++n), quand, login, action, ressource, ip, code);

        // Incidents récents, à heure fixe par rapport au démarrage.
        liste.Add(Entree(demarrage.AddMinutes(-14), null, "POST api/auth/connexion", "/api/auth/connexion (login=conseiller.05)", "10.10.30.22", "401"));
        liste.Add(Entree(demarrage.AddMinutes(-15), null, "POST api/auth/connexion", "/api/auth/connexion (login=conseiller.05)", "10.10.30.22", "401"));
        liste.Add(Entree(demarrage.AddMinutes(-47), "conseiller.02", "GET api/admin/statistiques", "/api/admin/statistiques", "10.10.30.21", "403"));
        liste.Add(Entree(demarrage.AddMinutes(-128), null, "POST api/auth/connexion", "/api/auth/connexion (login=a.houenou@mail.bj)", "10.10.30.31", "401"));
        liste.Add(Entree(demarrage.AddMinutes(-131), null, "POST api/auth/connexion", "/api/auth/connexion", "10.10.30.31", "429"));
        liste.Add(Entree(demarrage.AddMinutes(-190), "admin", "GET api/admin/audit/export", "/api/admin/audit/export (sha256=9f2c41d07be3a8e5)", "127.0.0.1", "200"));

        // Activité ordinaire : en remontant le temps, une entrée toutes les 4 à 40 minutes pendant les heures ouvrées.
        var quand = demarrage.AddMinutes(-3);
        var limite = demarrage.AddDays(-30);
        while (quand > limite)
        {
            var local = Format.EnAgence(quand);
            var minutes = local.Hour * 60 + local.Minute;
            if (local.DayOfWeek != DayOfWeek.Sunday && minutes is >= 7 * 60 + 30 and <= 19 * 60)
            {
                var (login, ip) = Employes[alea.Next(Employes.Length)];
                var profil = login.Split('.')[0];
                if (alea.Next(9) == 0)
                {
                    liste.Add(Entree(quand, login, "POST api/auth/connexion", $"/api/auth/connexion (login={login})", ip, "200"));
                }
                else
                {
                    var actions = ActionsParProfil[profil];
                    var (action, code) = actions[alea.Next(actions.Length)];
                    if (alea.Next(40) == 0) code = "403";
                    liste.Add(Entree(quand, login, action, Ressource(action, alea), ip, code));
                }
            }
            quand = quand.AddMinutes(-alea.Next(4, 41));
        }
        return liste.OrderByDescending(e => e.Horodatage).ToList();
    }
}
