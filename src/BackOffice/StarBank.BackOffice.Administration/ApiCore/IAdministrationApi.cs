namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Supervision de l'administrateur : statistiques, sessions, sécurité, journal d'audit, paramètres.
/// L'API Core expose (policy Administration ou Audit, administrateur uniquement) :
/// GET /api/admin/statistiques, GET /api/admin/securite/echecs-connexion?depuis=&amp;seuil=,
/// GET /api/audit?employeId=&amp;depuis=&amp;jusqua=&amp;resultat=&amp;page=&amp;taille=, GET /api/admin/audit/export (XML signé SHA-256)
/// et POST /api/admin/employes/{id}/revoquer-sessions.
/// ENDPOINTS MANQUANTS ou À COMPLÉTER :
/// <list type="bullet">
/// <item>la liste des sessions ouvertes (GET /api/admin/sessions : employé, rôle, adresse IP, ouverture, dernière activité) ;</item>
/// <item>le journal d'audit filtré par texte (login, action, ressource, IP), par « sensible » et par famille de résultats
/// (4xx, 5xx) : l'API ne filtre que sur un code exact ; et le résumé de la période (total, sensibles, refusés, employés distincts) ;</item>
/// <item>un libellé lisible et un indicateur « sensible » par entrée d'audit (l'écran les déduit de la route, voir <see cref="ClassementAudit"/>) ;</item>
/// <item>les paramètres de la banque (GET /api/admin/parametres : seuil de validation, limites du guichet, dépôt initial…),
/// aujourd'hui dispersés entre les écrans ou absents de l'API.</item>
/// </list>
/// Seule l'implémentation factice existe.
/// </summary>
public interface IAdministrationApi
{
    /// <summary>GET /api/admin/statistiques (sécurité sur les 24 dernières heures).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<StatistiquesAdmin> LireStatistiquesAsync(CancellationToken ct);

    /// <summary>Sessions ouvertes, les plus récemment actives d'abord. ENDPOINT MANQUANT.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct);

    /// <summary>GET /api/admin/securite/echecs-connexion : échecs par login et par adresse IP depuis cette date, les plus nombreux d'abord.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<EchecConnexion>> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct);

    /// <summary>Journal d'audit, du plus récent au plus ancien. GET /api/audit, À COMPLÉTER (texte, sensible, familles de résultats, résumé).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<PageAudit> RechercherAuditAsync(RechercheAudit recherche, CancellationToken ct);

    /// <summary>Toutes les entrées qui correspondent (sans pagination), pour l'export CSV, au plus <see cref="ExportMaximum"/>.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<EntreeAudit>> ExporterAuditAsync(RechercheAudit recherche, CancellationToken ct);

    /// <summary>Paramètres de la banque, en lecture. ENDPOINT MANQUANT (GET /api/admin/parametres).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct);

    public const int ExportMaximum = 5_000;
}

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
    int TransactionsSaisiesAujourdhui,
    Securite24h Securite);

/// <param name="AdresseIp">Adresse vue par l'API Core ; le nom du poste vient de la configuration du back-office.</param>
public sealed record SessionOuverte(string Login, string Role, string AdresseIp, DateTimeOffset OuverteLe, DateTimeOffset DerniereActivite);

public sealed record EchecConnexion(string Login, string AdresseIp, int Echecs, DateTimeOffset Dernier);

/// <summary>JournalAuditDto de l'API Core. Action = méthode et route (« POST api/transactions/{id:guid}/valider »).</summary>
/// <param name="Login">Nul quand l'appel n'est pas authentifié (connexion échouée d'un identifiant inconnu).</param>
/// <param name="Resultat">Code HTTP de la réponse (« 200 », « 401 »…).</param>
public sealed record EntreeAudit(Guid Id, DateTimeOffset Horodatage, string? Login, string Action, string Ressource, string AdresseIp, string Resultat);

public enum PeriodeAudit { Aujourdhui, SeptJours, TrenteJours }

public enum FiltreAudit { Tous, Sensibles, Refuses }

/// <param name="Texte">Login, action, ressource ou adresse IP (sans tenir compte de la casse ni des accents).</param>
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

public sealed record ParametreBanque(string Categorie, string Libelle, string Valeur, OrigineParametre Origine, string Description);
