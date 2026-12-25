namespace StarBank.BackOffice.Commun.ApiCore.Auth;

/// <summary>Première étape de la connexion : POST /api/auth/connexion.</summary>
public interface IAuthApi
{
    /// <summary>
    /// Défi à relever par le code à 6 chiffres (avec le secret à enrôler la première fois), jamais un jeton d'accès.
    /// Null si l'API refuse les identifiants (401), quel que soit le champ en cause.
    /// </summary>
    /// <exception cref="ApiCoreException">403 : compte verrouillé, second facteur bloqué ou délai d'enrôlement dépassé (détail à montrer à l'employé), ou API indisponible.</exception>
    Task<Defi?> ConnexionAsync(string login, string motDePasse, CancellationToken ct);
}

/// <summary>Second facteur (code à 6 chiffres de l'application d'authentification) : POST /api/auth/second-facteur.</summary>
public interface ISecondFacteurApi
{
    /// <summary>
    /// Authentification complète (jeton d'accès) si le code est bon ; null sur 401 (code faux ou déjà utilisé, défi expiré).
    /// </summary>
    /// <exception cref="ApiCoreException">403 : second facteur bloqué (un administrateur doit le réinitialiser), ou API indisponible.</exception>
    Task<Authentification?> VerifierCodeAsync(string jetonDefi, string code, CancellationToken ct);
}

/// <summary>Nouvelle saisie du mot de passe avant une action sensible : POST /api/auth/verification (sans ouvrir de session).</summary>
public interface IVerificationMotDePasseApi
{
    /// <exception cref="ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<bool> VerifierAsync(Guid employeId, string motDePasse, CancellationToken ct);
}

/// <summary>Issue d'un changement de mot de passe provisoire.</summary>
public enum ResultatChangementMotDePasse
{
    /// <summary>Mot de passe changé (204).</summary>
    Change,

    /// <summary>L'ancien mot de passe saisi est faux (401 avec détail).</summary>
    AncienIncorrect,

    /// <summary>L'API refuse le jeton provisoire lui-même (session fermée ou expirée) : il faut se reconnecter.</summary>
    SessionExpiree
}

/// <summary>
/// Changement du mot de passe provisoire : POST /api/auth/mot-de-passe avec le jeton provisoire, qui n'ouvre que cette route,
/// api/auth/moi et la déconnexion. Le jeton est passé explicitement : il n'est jamais rangé dans le cookie de session.
/// </summary>
public interface IChangementMotDePasseApi
{
    /// <exception cref="ApiCoreException">422 ou 400 (règle non respectée, détail à montrer), ou API indisponible.</exception>
    Task<ResultatChangementMotDePasse> ChangerAsync(string jeton, string ancienMotDePasse, string nouveauMotDePasse, CancellationToken ct);

    /// <summary>Ferme la session du jeton provisoire (POST api/auth/deconnexion) ; sans erreur si elle est déjà fermée.</summary>
    /// <exception cref="ApiCoreException">API indisponible.</exception>
    Task FermerSessionAsync(string jeton, CancellationToken ct);
}

/// <summary>Mot de passe choisi avec le lien à usage unique reçu par e-mail : POST /api/auth/choix-mot-de-passe, sans session.</summary>
public interface IChoixMotDePasseApi
{
    /// <returns>Faux si le lien est inconnu, expiré, déjà utilisé ou remplacé : l'API ne dit pas lequel.</returns>
    /// <exception cref="ApiCoreException">Mot de passe refusé, ou API indisponible.</exception>
    Task<bool> ChoisirAsync(string jeton, string nouveauMotDePasse, CancellationToken ct);
}

/// <summary>Déconnexion : POST /api/auth/deconnexion ferme la session du jeton présenté (204), qui ne sert plus à rien.</summary>
public interface IDeconnexionApi
{
    /// <exception cref="ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    /// <exception cref="JetonRefuseException">La session était déjà fermée ou expirée côté API.</exception>
    Task DeconnecterAsync(CancellationToken ct);
}

/// <summary>Les routes d'authentification de l'API Core (le jeton de l'employé est ajouté par JetonApiHandler quand il existe).</summary>
public sealed class HttpAuthApi(HttpClient http) : XmlApiClient(http), IAuthApi, ISecondFacteurApi, IVerificationMotDePasseApi, IDeconnexionApi, IChangementMotDePasseApi, IChoixMotDePasseApi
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

    private static Dictionary<string, string> Porteur(string jeton) => new() { ["Authorization"] = "Bearer " + jeton };

    public async Task<ResultatChangementMotDePasse> ChangerAsync(string jeton, string ancienMotDePasse, string nouveauMotDePasse, CancellationToken ct)
    {
        try
        {
            await PostSansReponseAsync("api/auth/mot-de-passe",
                new ChangementMotDePasseRequete { AncienMotDePasse = ancienMotDePasse, NouveauMotDePasse = nouveauMotDePasse },
                ct, Porteur(jeton));
            return ResultatChangementMotDePasse.Change;
        }
        catch (ApiCoreException e) when (e.Statut == System.Net.HttpStatusCode.Unauthorized)
        {
            // Ancien mot de passe faux : problème détaillé de l'API. Jeton refusé : 401 nu avec défi Bearer.
            return e.Probleme is null ? ResultatChangementMotDePasse.SessionExpiree : ResultatChangementMotDePasse.AncienIncorrect;
        }
    }

    public async Task<bool> ChoisirAsync(string jeton, string nouveauMotDePasse, CancellationToken ct)
    {
        try
        {
            await PostSansReponseAsync("api/auth/choix-mot-de-passe",
                new ChoixMotDePasseRequete { Jeton = jeton, NouveauMotDePasse = nouveauMotDePasse }, ct);
            return true;
        }
        catch (ApiCoreException e) when (e.Probleme?.Extensions.GetValueOrDefault("code") == "LienInvalide")
        {
            return false;
        }
    }

    public async Task FermerSessionAsync(string jeton, CancellationToken ct)
    {
        try { await PostSansReponseAsync<object>("api/auth/deconnexion", null, ct, Porteur(jeton)); }
        catch (ApiCoreException e) when (e.Statut == System.Net.HttpStatusCode.Unauthorized) { /* session déjà fermée */ }
    }
}
