using System.Net;
using Microsoft.Extensions.Options;

namespace StarBank.BackOffice.Securite;

public sealed class PosteOptions
{
    public const string Section = "BackOffice:Postes";

    /// <summary>Réseaux de l'agence, en notation CIDR (ex. 10.10.30.0/24).</summary>
    public List<string> ReseauxInternes { get; set; } = [];

    /// <summary>Nom affiché par adresse IP (ex. « 10.10.30.22 » : « poste-conseiller-01 »).</summary>
    public Dictionary<string, string> Noms { get; set; } = [];
}

/// <summary>Identifie le poste qui se connecte : adresse IP, nom connu, appartenance au réseau interne.</summary>
public sealed class ReseauInterne(IOptions<PosteOptions> options)
{
    public sealed record Poste(string Nom, string Adresse, bool Interne);

    public Poste Identifier(IPAddress? adresse)
    {
        if (adresse is null) return new Poste("poste inconnu", "—", false);
        if (adresse.IsIPv4MappedToIPv6) adresse = adresse.MapToIPv4();
        var texte = adresse.ToString();
        var nom = options.Value.Noms.TryGetValue(texte, out var n) ? n : texte;
        var interne = options.Value.ReseauxInternes.Any(r => IPNetwork.TryParse(r, out var reseau) && reseau.Contains(adresse));
        return new Poste(nom, texte, interne);
    }
}
