namespace StarBank.Application.Employes;

/// <summary>
/// Adresse du back-office telle que les employés l'ouvrent, pour les liens envoyés par e-mail. Toujours lue de la
/// configuration, jamais de la requête : un en-tête falsifié ne peut pas détourner un lien.
/// </summary>
public class BackOfficeOptions
{
    public const string Section = "BackOffice";

    public string Adresse { get; set; } = string.Empty;

    public bool Coherente() =>
        Uri.TryCreate(Adresse, UriKind.Absolute, out var u)
        && (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback))
        && u.Query.Length == 0 && u.Fragment.Length == 0;

    /// <summary>
    /// Le jeton est après « # » : le navigateur garde cette partie pour lui, elle n'arrive dans aucun journal de serveur.
    /// </summary>
    public string LienMotDePasse(string jeton) => $"{Adresse.TrimEnd('/')}/ChoisirMotDePasse#{jeton}";
}
