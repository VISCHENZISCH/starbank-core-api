using System.Net;
using Microsoft.Extensions.Options;

namespace StarBank.BackOffice.Securite;

public sealed class PosteOptions
{
    public const string Section = "BackOffice:Postes";

    /// <summary>Refuse la connexion depuis une adresse hors des réseaux internes (vrai par défaut).</summary>
    public bool ExigerReseauInterne { get; set; } = true;

    /// <summary>Réseaux de l'agence, en notation CIDR (ex. 10.10.30.0/24).</summary>
    public List<string> ReseauxInternes { get; set; } = [];

    /// <summary>
    /// Nom affiché par adresse IP (ex. 10.10.30.22 → poste-conseiller-01). Une liste et non un
    /// dictionnaire : « : » sépare les sections de configuration et casserait les clés IPv6.
    /// </summary>
    public List<NomPoste> Noms { get; set; } = [];
}

public sealed class NomPoste
{
    public string Adresse { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
}

/// <summary>Identifie le poste qui se connecte : adresse IP, nom connu, appartenance au réseau interne.</summary>
public sealed class ReseauInterne(IOptions<PosteOptions> options)
{
    public sealed record Poste(string Nom, string Adresse, bool Interne);

    /// <summary>
    /// Les deux adresses désignent-elles le même poste ? « ::1 » et « 127.0.0.1 » sont la machine elle-même : sur « localhost »,
    /// un navigateur passe de l'une à l'autre d'une requête à la suivante, et la connexion en deux étapes serait annulée à tort.
    /// </summary>
    public static bool MemePoste(string a, string b) =>
        a == b || (IPAddress.TryParse(a, out var x) && IPAddress.TryParse(b, out var y) && IPAddress.IsLoopback(x) && IPAddress.IsLoopback(y));

    /// <summary>Nom montré dans le menu : « #1 » pour la machine elle-même (« ::1 » ou « 127.0.0.1 ») quand elle n'a pas de nom configuré.</summary>
    public static string NomCourt(string poste) => IPAddress.TryParse(poste, out var a) && IPAddress.IsLoopback(a) ? "#1" : poste;

    public Poste Identifier(IPAddress? adresse)
    {
        if (adresse is null) return new Poste("poste inconnu", "—", false);
        if (adresse.IsIPv4MappedToIPv6) adresse = adresse.MapToIPv4();
        var texte = adresse.ToString();
        var nom = options.Value.Noms.FirstOrDefault(n => IPAddress.TryParse(n.Adresse, out var a) && a.Equals(adresse))?.Nom ?? texte;
        var interne = options.Value.ReseauxInternes.Any(r => IPNetwork.TryParse(r, out var reseau) && reseau.Contains(adresse));
        return new Poste(nom, texte, interne);
    }
}
