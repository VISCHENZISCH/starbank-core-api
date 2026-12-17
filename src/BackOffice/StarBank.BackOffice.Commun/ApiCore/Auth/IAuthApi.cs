namespace StarBank.BackOffice.Commun.ApiCore.Auth;

/// <summary>Connexion de l'employé : POST /api/auth/connexion (existe dans l'API Core).</summary>
public interface IAuthApi
{
    /// <summary>Null si l'API refuse les identifiants (401), quel que soit le champ en cause.</summary>
    Task<Authentification?> ConnexionAsync(string login, string motDePasse, CancellationToken ct);
}

/// <summary>
/// Second facteur (code à 6 chiffres de l'application d'authentification).
/// ENDPOINT MANQUANT dans l'API Core : seule l'implémentation factice existe.
/// </summary>
public interface ISecondFacteurApi
{
    Task<bool> VerifierCodeAsync(Guid employeId, string code, CancellationToken ct);
}

public sealed class HttpAuthApi(HttpClient http) : XmlApiClient(http), IAuthApi
{
    public Task<Authentification?> ConnexionAsync(string login, string motDePasse, CancellationToken ct) =>
        PostOuNullSi401Async<ConnexionRequete, Authentification>(
            "api/auth/connexion", new ConnexionRequete { Login = login, MotDePasse = motDePasse }, ct);
}
