using StarBank.BackOffice.Commun.Modules;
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
/// sept sessions ouvertes (dont celle de l'administrateur courant et un poste hors réseau) et les statistiques de l'API Core. Les chiffres de sécurité sont calculés sur ce journal.
/// ApiCore:Demo:EtatClients = « erreur » simule une panne ; « vide » : journal et sessions vides.
/// </summary>
public sealed class FakeAdministrationApi : IAdministrationApi
{
    public static Guid IdDe(int n) => Guid.Parse($"ad0a0d17-0000-4000-8000-{n:D12}");

    private readonly IOptions<DemoOptions> _demo;
    private readonly TimeProvider _horloge;
    private readonly DateTimeOffset _demarrage;
    private readonly IReadOnlyList<EntreeAudit> _journal;
    private readonly HashSet<Guid> _sessionsFermees = [];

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
            vide ? 0 : 4, 1_284, 97, vide ? 0 : 312, vide ? 0 : jour.Count(e => e.Action == "POST api/transactions" && e.Resultat == "201"),
            vide ? 0 : OuvertesMaintenant().Count, securite));
    }

    private static readonly (int N, string Login, string Role, string Ip, int OuverteIlYa, int ActifIlYa, bool Courante)[] Sessions =
    [
        (1, "guichet.01", "Guichetier", "10.10.30.31", 212, 1, false),
        (2, "conseiller.02", "Conseiller", "10.10.30.21", 248, 3, false),
        (3, "compta.01", "Comptable", "10.10.30.41", 195, 6, false),
        (4, "admin", "Administrateur", "127.0.0.1", 38, 0, true),
        (5, "conseiller.05", "Conseiller", "10.10.30.22", 131, 14, false),
        (6, "rh.01", "RH", "10.10.30.51", 96, 52, false),
        (7, "guichet.03", "Guichetier", "192.168.1.77", 61, 22, false),
    ];

    public static Guid IdSession(int n) => Guid.Parse($"5e550000-0000-4000-8000-{n:D12}");

    /// <summary>Employé d'une session de démonstration : celui de FakeAuthApi quand le login y figure, sinon un identifiant stable.</summary>
    public static Guid IdEmploye(string login) =>
        FakeAuthApi.Employes.FirstOrDefault(e => e.Login == login)?.Id
        ?? new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(login)));

    private List<SessionOuverte> OuvertesMaintenant()
    {
        var maintenant = _horloge.GetUtcNow();
        lock (_sessionsFermees)
            return Sessions
                .Where(s => !_sessionsFermees.Contains(IdSession(s.N)))
                .Select(s => new SessionOuverte(IdSession(s.N), IdEmploye(s.Login), s.Login, s.Role, s.Ip, maintenant.AddMinutes(-s.OuverteIlYa),
                    maintenant.AddMinutes(-s.ActifIlYa), _demarrage.AddHours(8), s.Courante))
                .OrderByDescending(s => s.DerniereActivite)
                .ToList();
    }

    public Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct)
    {
        SimulerPanne();
        IReadOnlyList<SessionOuverte> liste = Etat == "vide" ? [] : OuvertesMaintenant();
        return Task.FromResult(liste);
    }

    public Task<IssueFermetureSession> FermerSessionAsync(Guid id, CancellationToken ct)
    {
        SimulerPanne();
        var connue = Sessions.Where(s => IdSession(s.N) == id).ToList();
        if (connue.Count == 0) return Task.FromResult(IssueFermetureSession.Introuvable);
        if (connue[0].Courante) return Task.FromResult(IssueFermetureSession.SessionCourante);
        lock (_sessionsFermees)
            return Task.FromResult(_sessionsFermees.Add(id) ? IssueFermetureSession.Fermee : IssueFermetureSession.DejaFermee);
    }

    /// <summary>Ferme toutes les sessions de l'employé ; un employé inconnu (ni session ni compte de démonstration) : Introuvable.</summary>
    public Task<IssueRevocationSessions> RevoquerSessionsAsync(Guid employeId, CancellationToken ct)
    {
        SimulerPanne();
        var siennes = Sessions.Where(s => IdEmploye(s.Login) == employeId).Select(s => IdSession(s.N)).ToList();
        if (siennes.Count == 0 && FakeAuthApi.Employes.All(e => e.Id != employeId))
            return Task.FromResult(IssueRevocationSessions.Introuvable);
        lock (_sessionsFermees)
            foreach (var id in siennes) _sessionsFermees.Add(id);
        return Task.FromResult(IssueRevocationSessions.Faite);
    }

    public Task<EchecsConnexion> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct)
    {
        SimulerPanne();
        var echecs = Journal.Where(e => e.Horodatage >= depuis && e.Action == "POST api/auth/connexion" && e.Resultat is "401" or "429").ToList();
        var refus = echecs.Where(e => e.Resultat == "401").ToList();
        var logins = Employes.Select(e => e.Login).ToHashSet();
        var parLogin = refus
            .GroupBy(LoginTente)
            .Select(g => new EchecParLogin(g.Key, logins.Contains(g.Key), g.Count(), g.Max(e => e.Horodatage)))
            .OrderByDescending(e => e.Echecs).ThenByDescending(e => e.Dernier)
            .ToList();
        var parAdresse = echecs
            .GroupBy(e => e.AdresseIp)
            .Select(g => new EchecParAdresse(g.Key, g.Count(e => e.Resultat == "401"), g.Count(e => e.Resultat == "429"),
                g.Where(e => e.Resultat == "401").Select(LoginTente).Distinct().Count(), g.Max(e => e.Horodatage)))
            .OrderByDescending(e => e.Echecs + e.Bloquees).ThenByDescending(e => e.Dernier)
            .ToList();
        return Task.FromResult(new EchecsConnexion(refus.Count, echecs.Count - refus.Count, parLogin, parAdresse));
    }

    /// <summary>Le journal de démonstration ne note que le mot de passe : une connexion acceptée y vaut une connexion réussie.</summary>
    public Task<ConnexionsEmployes> LireConnexionsAsync(CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = _horloge.GetUtcNow();
        static DateOnly Jour(DateTimeOffset d) => DateOnly.FromDateTime(Format.EnAgence(d).DateTime);
        var premier = Jour(maintenant).AddDays(-6);
        var connexions = Journal.Where(e => e.Action == "POST api/auth/connexion" && e.Horodatage <= maintenant && Jour(e.Horodatage) >= premier).ToList();
        var logins = Employes.Select(e => e.Login).ToHashSet();
        return Task.FromResult(new ConnexionsEmployes(
            Enumerable.Range(0, 7).Select(premier.AddDays).Select(j =>
            {
                var duJour = connexions.Where(e => Jour(e.Horodatage) == j).ToList();
                return new ConnexionsJour(j, duJour.Count(e => e.Resultat == "200"), duJour.Count(e => e.Resultat != "200"), duJour.Count(e => e.Resultat == "429"));
            }).ToList(),
            connexions.Where(e => e.Resultat is "401" or "403").GroupBy(LoginTente)
                .Select(g => new EchecParLogin(g.Key, logins.Contains(g.Key), g.Count(), g.Max(e => e.Horodatage)))
                .OrderByDescending(e => e.Echecs).ThenByDescending(e => e.Dernier).Take(10).ToList()));
    }

    /// <summary>« /api/auth/connexion (login=conseiller.05) » → « conseiller.05 ».</summary>
    private static string LoginTente(EntreeAudit e)
    {
        var i = e.Ressource.IndexOf("(login=", StringComparison.Ordinal);
        return e.Login ?? (i < 0 ? "inconnu" : e.Ressource[(i + 7)..].TrimEnd(')'));
    }

    // ---------- Journal d'audit ----------

    private List<EntreeAudit> Filtrer(RechercheAudit r, out ResumeAudit resume)
    {
        var maintenant = _horloge.GetUtcNow();
        var debut = PeriodesAudit.Debut(r.Periode, maintenant);
        var periode = Journal.Where(e => e.Horodatage >= debut && e.Horodatage <= maintenant).ToList();
        resume = new ResumeAudit(periode.Count, periode.Count(e => e.Sensible), periode.Count(ClassementAudit.EstRefus),
            periode.Select(e => e.Login).Where(l => l is not null).Distinct().Count());
        var texte = r.Texte?.Trim();
        return periode
            .Where(e => r.Filtre switch
            {
                FiltreAudit.Sensibles => e.Sensible,
                FiltreAudit.Refuses => ClassementAudit.EstRefus(e),
                _ => true
            })
            .Where(e => string.IsNullOrEmpty(texte) || Contient(e.Login, texte) || Contient(e.Action, texte) || Contient(e.Libelle, texte)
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

    private readonly Dictionary<string, (DateTimeOffset Le, string Par)> _exports = [];

    /// <summary>Même XML et même empreinte que l'API Core ; l'export est mémorisé, comme l'API le trace dans le journal.</summary>
    public Task<ExportAudit> ExporterAuditAsync(RechercheAudit r, CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = _horloge.GetUtcNow();
        var entrees = Filtrer(r, out _);
        var (contenu, empreinte) = ExportFactice.Produire(entrees, PeriodesAudit.Debut(r.Periode, maintenant), maintenant, maintenant, "admin",
            login => login is null ? null : IdEmploye(login), ExportFactice.Filtres(r));
        lock (_exports) _exports[empreinte] = (maintenant, "admin");
        return Task.FromResult(new ExportAudit($"audit-{maintenant.UtcDateTime:yyyyMMdd-HHmm}.xml", contenu));
    }

    public Task<VerificationExport> VerifierExportAsync(byte[] fichier, CancellationToken ct)
    {
        SimulerPanne();
        (string? declaree, string recalculee, int nombre, string? filtres) lu;
        try { lu = ExportFactice.Lire(fichier); }
        catch (FormatException e)
        {
            throw new ApiCoreException(HttpStatusCode.UnprocessableEntity, "L'API Core a répondu 422.",
                probleme: new ProblemeApi("Règle métier non respectée", e.Message, new Dictionary<string, string>()));
        }
        (DateTimeOffset Le, string Par)? export;
        lock (_exports) export = _exports.TryGetValue(lu.recalculee, out var trouve) ? trouve : null;
        var intact = string.Equals(lu.declaree, lu.recalculee, StringComparison.OrdinalIgnoreCase);
        var verdict = (intact, export is not null) switch
        {
            (true, true) => "Authentique : contenu intact et export enregistré au journal d'audit.",
            (true, false) => "Non reconnu : l'empreinte du fichier est cohérente, mais aucun export de StarBank ne la porte. Le fichier a pu être fabriqué ou modifié puis ré-empreinté.",
            (false, true) => "Empreinte du fichier altérée, mais le contenu correspond à un export enregistré.",
            _ => "Altéré : le contenu ne correspond ni à l'empreinte du fichier ni à aucun export enregistré."
        };
        return Task.FromResult(new VerificationExport(intact && export is not null, intact, export is not null, verdict, lu.nombre,
            lu.declaree, lu.recalculee, export?.Le, export?.Par, lu.filtres));
    }

    // ---------- Paramètres ----------

    public Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct)
    {
        SimulerPanne();
        // Mêmes clés, catégories et valeurs par défaut que GET /api/admin/parametres (CatalogueParametres de l'API Core) :
        // la fusion avec les réglages du back-office se fait sur la clé, une clé inventée ici fausserait la démonstration.
        IReadOnlyList<ParametreBanque> liste =
        [
            new("Guichet", "Guichet:SeuilValidation", "Seuil de validation", "1000000", OrigineParametre.ApiCore,
                "Au-delà de ce montant, une opération attend la validation d'un comptable.", SourceParametre.Configuration),
            new("Guichet", "Guichet:MontantMinimum", "Montant minimum", "1000", OrigineParametre.ApiCore, "Montant le plus bas accepté pour une opération de guichet.", SourceParametre.Configuration),
            new("Guichet", "Guichet:MontantMaximum", "Montant maximum", "50000000", OrigineParametre.ApiCore, "Montant le plus haut accepté pour une opération de guichet.", SourceParametre.Configuration),
            new("Guichet", "Guichet:FondsMaximum", "Fonds maximum", "100000000", OrigineParametre.ApiCore, "Plafond des fonds d'ouverture déclarés pour une caisse.", SourceParametre.Configuration),
            new("Comptes", "Code:AccesEnLigne:DelaiCodeApresChangementCourrielHeures", "Délai d'un code après changement d'e-mail", "24", OrigineParametre.ApiCore,
                "Heures sans code d'accès en ligne après un changement d'adresse e-mail ; l'ancienne adresse est avertie.", SourceParametre.Code),
            new("Jeton d'accès", "Jwt:DureeMinutes", "Durée de vie du jeton", "480", OrigineParametre.ApiCore, "Minutes de validité d'un jeton d'accès, donc d'une session.", SourceParametre.Configuration),
            new("Second facteur", "Code:SecondFacteur:EchecsMax", "Codes erronés avant blocage", "5", OrigineParametre.ApiCore,
                "Au-delà, le second facteur reste bloqué jusqu'à sa réinitialisation par un administrateur.", SourceParametre.Code),
            new("Quotas de connexion", "Code:Connexion:Tentatives", "Tentatives par fenêtre", "10", OrigineParametre.ApiCore,
                "Connexions, codes, vérifications et changements de mot de passe par adresse IP et par fenêtre.", SourceParametre.Code),
            new("Second facteur", "Code:SecondFacteur:DelaiEnrolementHeures", "Délai d'enrôlement", "72", OrigineParametre.ApiCore,
                "Heures laissées après la création ou la réinitialisation pour enrôler l'application ; au-delà, un administrateur doit le réinitialiser.", SourceParametre.Code),
            new("Quotas de connexion", "Code:Connexion:EchecsMotDePasseMax", "Mots de passe erronés avant verrouillage", "5", OrigineParametre.ApiCore,
                "Échecs consécutifs sur un même compte, quelle que soit l'adresse IP.", SourceParametre.Code),
            new("Quotas de connexion", "Code:Connexion:DureeVerrouillageMinutes", "Durée du verrouillage", "15", OrigineParametre.ApiCore,
                "Minutes pendant lesquelles le compte refuse toute connexion.", SourceParametre.Code),
            new("Quotas de connexion", "Code:Connexion:FenetreSecondes", "Fenêtre du quota (secondes)", "60", OrigineParametre.ApiCore, "Durée de la fenêtre du quota ; au-delà, l'API répond 429.", SourceParametre.Code),
            new("Mots de passe", "Code:MotDePasse:LongueurMin", "Longueur minimale", "12", OrigineParametre.ApiCore, "Caractères exigés à la création, à la réinitialisation et au changement.", SourceParametre.Code),
            new("E-mails", "Courriel:Simulation", "Envoi simulé", "true", OrigineParametre.ApiCore, "Si oui, aucun e-mail ne part réellement.", SourceParametre.Configuration),
            new("E-mails", "Code:Courriel:EssaisMax", "Essais d'envoi", "8", OrigineParametre.ApiCore, "Nombre d'essais, répartis sur environ 22 heures, avant d'abandonner un e-mail.", SourceParametre.Code),
            new("Audit et sessions", "Code:Audit:ExportJoursMax", "Période maximale d'un export (jours)", "366", OrigineParametre.ApiCore, "Durée la plus longue d'un export du journal d'audit.", SourceParametre.Code),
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

    /// <summary>Libellé et caractère sensible tels que l'API Core les classe, pour les routes que la démonstration produit.</summary>
    private static readonly (string Action, string Libelle, bool Sensible)[] Routes =
    [
        ("POST api/auth/connexion", "Connexion", false),
        ("POST api/auth/second-facteur", "Second facteur (code et enrôlement)", false),
        ("POST api/transactions", "Saisie d'une opération", false),
        ("POST api/transactions/{id:guid}/valider", "Validation d'une transaction", true),
        ("POST api/transactions/{id:guid}/rejeter", "Rejet d'une transaction", true),
        ("GET api/transactions/{id:guid}", "Consultation d'une transaction", false),
        ("POST api/comptes", "Ouverture d'un compte", false),
        ("POST api/comptes/{id:guid}/bloquer", "Blocage d'un compte", true),
        ("GET api/comptes/{id:guid}/transactions", "Consultation des opérations d'un compte", false),
        ("POST api/clients", "Création d'un client", false),
        ("GET api/clients/{id:guid}", "Consultation d'une fiche client", false),
        ("PUT api/clients/{id:guid}/piece", "Enregistrement de la pièce d'un client", true),
        ("POST api/employes", "Création d'un employé", true),
        ("POST api/employes/{id:guid}/desactiver", "Désactivation d'un employé", true),
        ("GET api/admin/statistiques", "Statistiques d'administration", false),
        ("GET api/admin/audit/export", "Export du journal d'audit", true),
        ("POST api/admin/employes/{id:guid}/revoquer-sessions", "Révocation des sessions d'un employé", true),
        ("GET api/audit", "Consultation du journal d'audit", false),
    ];

    private static readonly Dictionary<string, string> Motifs = new()
    {
        ["POST api/transactions/{id:guid}/rejeter"] = "Signature différente du spécimen enregistré, client à recontacter.",
        ["POST api/comptes/{id:guid}/bloquer"] = "Opérations inhabituelles signalées par le client, vérification en cours.",
        ["POST api/employes/{id:guid}/desactiver"] = "Départ de l'employé, dernier jour travaillé confirmé par la direction.",
    };

    private static (string Libelle, bool Sensible) Classer(string action, string code)
    {
        var route = Routes.FirstOrDefault(r => r.Action == action);
        var sensible = route.Sensible || code is "403" or "429" || (code == "401" && action is "POST api/auth/connexion" or "POST api/auth/second-facteur");
        return (route.Libelle ?? action, sensible);
    }

    private static string Ressource(string action, Random alea) =>
        "/" + action[(action.IndexOf(' ') + 1)..].Replace("{id:guid}", new Guid(alea.Next(), (short)alea.Next(), (short)alea.Next(), 8, 0, 0, 0, 0, 0, 0, (byte)alea.Next(256)).ToString());

    private static IReadOnlyList<EntreeAudit> Generer(DateTimeOffset demarrage)
    {
        var alea = new Random(20_261_218);
        var liste = new List<EntreeAudit>();
        var n = 0;
        EntreeAudit Entree(DateTimeOffset quand, string? login, string action, string ressource, string ip, string code)
        {
            var (libelle, sensible) = Classer(action, code);
            return new(IdDe(++n), quand, login, action, ressource, ip, code, libelle, sensible, Motifs.GetValueOrDefault(action));
        }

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

        // Refus des jours précédents : quelques oublis, puis une série sur un même compte il y a trois jours.
        foreach (var (jours, login, ip, essais) in new[] { (1, "rh.01", "10.10.30.51", 1), (2, "guichet.01", "10.10.30.31", 2), (3, "compta.02", "192.168.1.77", 9), (5, "conseiller.05", "10.10.30.22", 1) })
            for (var i = 0; i < essais; i++)
                liste.Add(Entree(demarrage.AddDays(-jours).AddSeconds(-20 * i), null, "POST api/auth/connexion", $"/api/auth/connexion (login={login})", ip, i < 5 ? "401" : "403"));
        return liste.OrderByDescending(e => e.Horodatage).ToList();
    }
}
