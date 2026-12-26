using StarBank.BackOffice.Commun.Modules;
namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Supervision de l'administrateur : statistiques, sessions, sécurité, journal d'audit, paramètres.
/// Routes de l'API Core (policy Administration, ou Audit pour le journal) :
/// GET /api/admin/statistiques, GET /api/admin/sessions, POST /api/admin/sessions/{id}/fermer,
/// POST /api/admin/employes/{id}/revoquer-sessions,
/// GET /api/admin/securite/echecs-connexion?depuis=, GET /api/admin/securite/connexions, GET /api/audit?depuis=&amp;jusqua=&amp;q=&amp;sensible=&amp;famille=&amp;page=&amp;taille=
/// (libellé, caractère sensible et résumé de la période fournis par l'API) et GET /api/admin/parametres.
/// Implémentation HTTP : <see cref="HttpAdministrationApi"/> ; implémentation factice (ApiCore:Factices:Administration) : <see cref="FakeAdministrationApi"/>.
/// </summary>
public interface IAdministrationApi
{
    /// <summary>GET /api/admin/statistiques (sécurité sur les 24 dernières heures).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<StatistiquesAdmin> LireStatistiquesAsync(CancellationToken ct);

    /// <summary>GET /api/admin/sessions : sessions ni fermées ni expirées, les plus récemment actives d'abord.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct);

    /// <summary>
    /// POST /api/admin/sessions/{id}/fermer : l'employé doit se reconnecter. 404 : <see cref="IssueFermetureSession.Introuvable"/> ;
    /// 422 « SessionFermee » : <see cref="IssueFermetureSession.DejaFermee"/> ; 422 « SessionCourante » : <see cref="IssueFermetureSession.SessionCourante"/>.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une autre erreur.</exception>
    Task<IssueFermetureSession> FermerSessionAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// POST /api/admin/employes/{id}/revoquer-sessions : toutes les sessions de l'employé sont fermées et ses jetons refusés
    /// (200, l'employé en retour). 404 : <see cref="IssueRevocationSessions.Introuvable"/>.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une autre erreur.</exception>
    Task<IssueRevocationSessions> RevoquerSessionsAsync(Guid employeId, CancellationToken ct);

    /// <summary>GET /api/admin/securite/echecs-connexion : échecs par identifiant et par adresse IP depuis cette date, les plus nombreux d'abord.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<EchecsConnexion> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct);

    /// <summary>GET /api/admin/securite/connexions : connexions par jour sur sept jours et identifiants les plus refusés.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ConnexionsEmployes> LireConnexionsAsync(CancellationToken ct);

    /// <summary>Journal d'audit, du plus récent au plus ancien (GET /api/audit).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<PageAudit> RechercherAuditAsync(RechercheAudit recherche, CancellationToken ct);

    /// <summary>
    /// GET /api/admin/audit/export (période, texte, sensibles, refus) : le fichier XML signé, tel que l'API Core l'a produit
    /// (octets inchangés : l'empreinte qu'il porte et qu'elle enregistre au journal ne se recalcule pas).
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur, ou le fichier dépasse <see cref="TailleMaxExport"/>.</exception>
    Task<ExportAudit> ExporterAuditAsync(RechercheAudit recherche, CancellationToken ct);

    /// <summary>
    /// POST /api/admin/audit/export/verifier : le fichier est envoyé tel quel. 422 (« ce n'est pas un export », XML illisible) :
    /// <see cref="Commun.ApiCore.ApiCoreException"/> avec le détail à montrer.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou refuse le fichier.</exception>
    Task<VerificationExport> VerifierExportAsync(byte[] fichier, CancellationToken ct);
    /// <summary>GET /api/admin/parametres : les réglages que l'API Core applique réellement (valeurs en texte invariant).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct);

    /// <summary>Taille maximale d'un export reçu de l'API Core (au-delà : réduire la période ou filtrer).</summary>
    public const long TailleMaxExport = 50L * 1024 * 1024;

    /// <summary>
    /// Taille maximale d'un fichier d'export téléversé pour vérification : la même que celle d'un export, pour que tout fichier
    /// livré par le back-office puisse être vérifié (l'API Core en accepte 200 Mo).
    /// </summary>
    public const long TailleMaxVerification = TailleMaxExport;

    /// <summary>« 50 Mo » : la limite affichée à l'administrateur.</summary>
    public static string TailleMaxVerificationTexte => $"{TailleMaxVerification / (1024 * 1024)} Mo";

    /// <summary>Taille maximale d'une page de GET /api/audit.</summary>
    public const int TailleMaxPageAudit = 500;
}

public enum IssueFermetureSession { Fermee, Introuvable, DejaFermee, SessionCourante }

public enum IssueRevocationSessions { Faite, Introuvable }

public sealed record StatRole(string Role, int Total, int Actifs);

public sealed record StatDevise(string Code, int Comptes, decimal Encours);

/// <summary>StatsSecuriteDto de l'API Core : 24 dernières heures.</summary>
public sealed record Securite24h(int ConnexionsReussies, int ConnexionsEchouees, int JetonsRefuses, int AccesInterdits, int LimitesAtteintes, int ErreursServeur);

/// <summary>StatistiquesDto de l'API Core.</summary>
public sealed record StatistiquesAdmin(
    DateTimeOffset GenereLe,
    int EmployesTotal,
    int EmployesActifs,
    int MotsDePasseProvisoires,
    IReadOnlyList<StatRole> ParRole,
    int ClientsTotal,
    int ClientsActifs,
    int ComptesTotal,
    int ComptesBloques,
    IReadOnlyList<StatDevise> ParDevise,
    int TransactionsEnAttente,
    int TransactionsValidees,
    int TransactionsRejetees,
    int TransactionsExecutees,
    int TransactionsSaisiesAujourdhui,
    int SessionsOuvertes,
    Securite24h Securite);

/// <param name="Id">Identifiant de la session (revendication « sid » du jeton) : sert à la fermer.</param>
/// <param name="EmployeId">Employé de la session : sert à révoquer toutes ses sessions.</param>
/// <param name="AdresseIp">Adresse vue par l'API Core ; le nom du poste vient de la configuration du back-office.</param>
/// <param name="Courante">Session de l'administrateur qui regarde l'écran : elle ne se ferme pas ici (il se déconnecte).</param>
public sealed record SessionOuverte(Guid Id, Guid EmployeId, string Login, string Role, string AdresseIp, DateTimeOffset OuverteLe,
    DateTimeOffset DerniereActivite, DateTimeOffset ExpireLe, bool Courante);

/// <param name="LoginExistant">Faux : identifiant inconnu, signe typique d'un balayage d'identifiants.</param>
public sealed record EchecParLogin(string Login, bool LoginExistant, int Echecs, DateTimeOffset Dernier);

/// <param name="Jours">Sept jours de l'agence, du plus ancien à aujourd'hui.</param>
/// <param name="ComptesVises">Les plus refusés d'abord, dix au plus.</param>
public sealed record ConnexionsEmployes(IReadOnlyList<ConnexionsJour> Jours, IReadOnlyList<EchecParLogin> ComptesVises);

/// <param name="Reussies">Mot de passe et second facteur acceptés.</param>
/// <param name="Bloquees">Parmi les refusées, celles que la limite de débit de l'API a arrêtées.</param>
public sealed record ConnexionsJour(DateOnly Jour, int Reussies, int Refusees, int Bloquees);

/// <param name="Bloquees">Tentatives stoppées par la limite de débit (429).</param>
public sealed record EchecParAdresse(string AdresseIp, int Echecs, int Bloquees, int LoginsDistincts, DateTimeOffset Dernier);

/// <summary>EchecsConnexionDto de l'API Core : les échecs depuis une date, par identifiant et par adresse.</summary>
public sealed record EchecsConnexion(int TotalEchecs, int TotalBloquees, IReadOnlyList<EchecParLogin> ParLogin, IReadOnlyList<EchecParAdresse> ParAdresse);

/// <summary>JournalAuditDto de l'API Core. Action = méthode et route (« POST api/transactions/{id:guid}/valider »).</summary>
/// <param name="Libelle">Libellé lisible, classé par l'API Core (la route elle-même quand elle est inconnue).</param>
/// <param name="Sensible">Décision irréversible, acte de sécurité ou d'habilitation, export ; ou refus 403 / 429 (401 à la connexion).</param>
/// <param name="Login">Nul quand l'appel n'est pas authentifié (connexion échouée d'un identifiant inconnu).</param>
/// <param name="Resultat">Code HTTP de la réponse (« 200 », « 401 »…).</param>
/// <param name="Motif">Motif saisi pour une action sensible ; nul quand il n'y en a pas.</param>
public sealed record EntreeAudit(Guid Id, DateTimeOffset Horodatage, string? Login, string Action, string Ressource, string AdresseIp, string Resultat, string Libelle, bool Sensible, string? Motif = null);

public enum PeriodeAudit { Aujourdhui, SeptJours, TrenteJours }

public static class PeriodesAudit
{
    /// <summary>Début de la période, à minuit heure de l'agence : aujourd'hui, ou les 7 / 30 derniers jours, aujourd'hui compris.</summary>
    public static DateTimeOffset Debut(PeriodeAudit p, DateTimeOffset maintenant)
    {
        var l = Commun.Formatage.Format.EnAgence(maintenant);
        var minuit = new DateTimeOffset(l.Year, l.Month, l.Day, 0, 0, 0, l.Offset);
        return p switch
        {
            PeriodeAudit.Aujourdhui => minuit,
            PeriodeAudit.TrenteJours => minuit.AddDays(-29),
            _ => minuit.AddDays(-6),
        };
    }
}

public enum FiltreAudit { Tous, Sensibles, Refuses }

/// <param name="Texte">Login, action, libellé, ressource ou adresse IP (sans tenir compte de la casse ni des accents).</param>
public sealed record RechercheAudit(PeriodeAudit Periode, FiltreAudit Filtre, string? Texte, int Page, int Taille);

/// <summary>Résumé de la période seule, sans le filtre ni la recherche.</summary>
public sealed record ResumeAudit(int Evenements, int Sensibles, int Refuses, int Employes);

public sealed record PageAudit(IReadOnlyList<EntreeAudit> Entrees, int Total, int Page, int Taille, ResumeAudit Resume);

public enum OrigineParametre
{
    /// <summary>Appliqué par l'API Core.</summary>
    ApiCore,
    /// <summary>Appliqué par le back-office seulement (configuration ou code de l'écran).</summary>
    BackOffice,
    /// <summary>Règle métier que l'API Core n'applique pas encore.</summary>
    Manquant,
}

/// <param name="Cle">Clé stable du réglage (« Guichet:SeuilValidation ») : sert à rapprocher les réglages de l'API Core et ceux du back-office.</param>
/// <param name="Valeur">Texte invariant (« 1000000 », « true ») ; la mise en forme se fait à l'affichage.</param>
/// <param name="Source">Modifiable dans la configuration, ou fixé dans le code (clé préfixée « Code: » côté API Core).</param>
public sealed record ParametreBanque(string Categorie, string Cle, string Libelle, string Valeur, OrigineParametre Origine, string Description, SourceParametre Source);

/// <summary>Fichier d'export du journal, tel que l'API Core l'a produit.</summary>
public sealed record ExportAudit(string NomFichier, byte[] Contenu);

public enum IssueVerificationExport
{
    /// <summary>Contenu intact et export enregistré au journal d'audit.</summary>
    Integre,
    /// <summary>Le contenu ne correspond pas à l'empreinte du fichier : il a été modifié.</summary>
    Modifie,
    /// <summary>Contenu cohérent avec son empreinte, mais aucun export de StarBank ne la porte.</summary>
    Inconnu
}

/// <summary>VerificationExportDto de l'API Core.</summary>
/// <param name="Verdict">Phrase de l'API Core, à montrer telle quelle.</param>
/// <param name="ExporteLe">Date de l'export enregistré au journal ; nulle si l'export est inconnu.</param>
/// <param name="ExportePar">Auteur de l'export enregistré au journal ; nul si l'export est inconnu.</param>
/// <param name="Filtres">Filtres déclarés par le fichier (« q=…;sensible=true;famille=refus », comptés dans l'empreinte) ; null pour un export complet.</param>
public sealed record VerificationExport(bool Authentique, bool ContenuIntact, bool EnregistreAuJournal, string Verdict, int NombreEntrees,
    string? EmpreinteFichier, string EmpreinteRecalculee, DateTimeOffset? ExporteLe, string? ExportePar, string? Filtres = null)
{
    /// <summary>Intègre : authentique. Inconnu : contenu intact mais export non enregistré. Modifié : tout le reste.</summary>
    public IssueVerificationExport Issue =>
        Authentique ? IssueVerificationExport.Integre
        : ContenuIntact && !EnregistreAuJournal ? IssueVerificationExport.Inconnu
        : IssueVerificationExport.Modifie;
}
