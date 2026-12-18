using System.Net;

namespace StarBank.BackOffice.Administration.Supervision;

/// <summary>
/// Lecture seule de la section « BackOffice:Postes » (même forme que PosteOptions de l'hôte, qui n'est pas visible
/// depuis un module) : réseaux internes autorisés, noms des postes, contrôle à la connexion.
/// La modification se fait dans la configuration du serveur, jamais depuis l'écran.
/// </summary>
public sealed class ConfigurationPostes
{
    public const string Section = "BackOffice:Postes";

    public bool ExigerReseauInterne { get; set; } = true;
    public List<string> ReseauxInternes { get; set; } = [];
    public List<NomPosteConfigure> Noms { get; set; } = [];

    /// <summary>Nom configuré pour cette adresse, ou null.</summary>
    public string? NomDe(string adresse) =>
        IPAddress.TryParse(adresse, out var ip)
            ? Noms.FirstOrDefault(n => IPAddress.TryParse(n.Adresse, out var a) && a.Equals(ip))?.Nom
            : null;

    /// <summary>L'adresse appartient-elle à l'un des réseaux internes ? Une adresse illisible n'y appartient pas.</summary>
    public bool EstInterne(string adresse)
    {
        if (!IPAddress.TryParse(adresse, out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ReseauxInternes.Any(r => IPNetwork.TryParse(r, out var reseau) && reseau.Contains(ip));
    }
}

public sealed class NomPosteConfigure
{
    public string Adresse { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
}
