namespace StarBank.BackOffice.Commun.ApiCore.Auth;

/// <summary>Première étape de la connexion : POST /api/auth/connexion.</summary>
public interface IAuthApi
{
    /// <summary>
    /// Défi à relever par le code à 6 chiffres (avec le secret à enrôler la première fois), jamais un jeton d'accès.
    /// Null si l'API refuse les identifiants (401), quel que soit le champ en cause.
    /// </summary>
    /// <exception cref="ApiCoreException">403 : second facteur bloqué (détail à montrer à l'employé), ou API indisponible.</exception>
    Task<Defi?> ConnexionAsync(string login, string motDePasse, CancellationToken ct);
}

/// <summary>Second facteur (code à 6 chiffres de l'application d'authentification) : POST /api/auth/second-facteur.</summary>
public interface ISecondFacteurApi
{
    /// <summary>
    /// Authentification complète (jeton d'accès) si le code est bon ; null sur 401 (code faux ou déjà utilisé, défi expiré).
    /// </summary>
    /// <exception cref="ApiCoreException">403 : second facteur bloqué (la RH doit le réinitialiser), ou API indisponible.</exception>
    Task<Authentification?> VerifierCodeAsync(string jetonDefi, string code, CancellationToken ct);
}

/// <summary>Nouvelle saisie du mot de passe avant une action sensible : POST /api/auth/verification (sans ouvrir de session).</summary>
public interface IVerificationMotDePasseApi
{
    /// <exception cref="ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<bool> VerifierAsync(Guid employeId, string motDePasse, CancellationToken ct);
}

/// <summary>Déconnexion : POST /api/auth/deconnexion ferme la session du jeton présenté (204), qui ne sert plus à rien.</summary>
public interface IDeconnexionApi
{
    /// <exception cref="ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    /// <exception cref="JetonRefuseException">La session était déjà fermée ou expirée côté API.</exception>
    Task DeconnecterAsync(CancellationToken ct);
}

/// <summary>Les routes d'authentification de l'API Core (le jeton de l'employé est ajouté par JetonApiHandler quand il existe).</summary>
public sealed class HttpAuthApi(HttpClient http) : XmlApiClient(http), IAuthApi, ISecondFacteurApi, IVerificationMotDePasseApi, IDeconnexionApi
{
    public Task<Defi?> ConnexionAsync(string login, string motDePasse, CancellationToken ct) =>
        PostOuNullSi401Async<ConnexionRequete, Defi>(
            "api/auth/connexion", new ConnexionRequete { Login = login, MotDePasse = motDePasse }, ct);

    public Task<Authentification?> VerifierCodeAsync(string jetonDefi, string code, CancellationToken ct) =>
        PostOuNullSi401Async<SecondFacteurRequete, Authentification>(
            "api/auth/second-facteur", new SecondFacteurRequete { Defi = jetonDefi, Code = code }, ct);

    /// <summary>L'identifiant est celui de la session : l'API vérifie le mot de passe de l'employé du jeton.</summary>
    public async Task<bool> VerifierAsync(Guid employeId, string motDePasse, CancellationToken ct) =>
        (await PostAsync<VerificationRequete, ResultatVerification>(
            "api/auth/verification", new VerificationRequete { MotDePasse = motDePasse }, ct)).Valide;

    public Task DeconnecterAsync(CancellationToken ct) => PostSansReponseAsync<object>("api/auth/deconnexion", null, ct);
}
