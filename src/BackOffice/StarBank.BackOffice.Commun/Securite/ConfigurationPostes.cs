using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace StarBank.BackOffice.Commun.Securite;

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

    public const string PosteInconnu = "poste inconnu";

    /// <summary>Nom configuré, ou « poste inconnu » : l'écran le met en évidence.</summary>
    public string NomAffiche(string adresse) => NomDe(adresse) ?? PosteInconnu;

    /// <summary>Nom configuré pour cette adresse, ou null.</summary>
    public string? NomDe(string adresse) =>
        IPAddress.TryParse(adresse, out var ip)
            ? Noms.FirstOrDefault(n => IPAddress.TryParse(n.Adresse, out var a) && Ipv4(a).Equals(Ipv4(ip)))?.Nom
            : null;

    /// <summary>« ::ffff:10.10.30.21 » (pile double) et « 10.10.30.21 » désignent le même poste.</summary>
    private static IPAddress Ipv4(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;

    /// <summary>L'adresse appartient-elle à l'un des réseaux internes ? Une adresse illisible n'y appartient pas.</summary>
    public bool EstInterne(string adresse)
    {
        if (!IPAddress.TryParse(adresse, out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ReseauxInternes.Any(r => IPNetwork.TryParse(r, out var reseau) && reseau.Contains(ip));
    }
}

public static class EnregistrementConfigurationPostes
{
    private sealed class Marqueur;

    /// <summary>
    /// Lie « BackOffice:Postes » une seule fois, quel que soit le nombre de modules qui l'appellent (Administration, RH) :
    /// deux liaisons ajouteraient deux fois chaque réseau et chaque poste nommé aux listes.
    /// </summary>
    public static IServiceCollection AjouterConfigurationPostes(this IServiceCollection services, IConfiguration configuration)
    {
        if (services.Any(d => d.ServiceType == typeof(Marqueur))) return services;
        services.AddSingleton<Marqueur>();
        services.Configure<ConfigurationPostes>(configuration.GetSection(ConfigurationPostes.Section));
        return services;
    }
}

public sealed class NomPosteConfigure
{
    public string Adresse { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
}
