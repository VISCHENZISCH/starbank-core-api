using System.ComponentModel.DataAnnotations;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>Section « ApiCore » de la configuration.</summary>
public sealed class ApiCoreOptions
{
    public const string Section = "ApiCore";

    /// <summary>Adresse de l'API Core, ex. https://10.10.20.20/.</summary>
    [Required] public Uri? BaseUrl { get; set; }

    [Range(1, 120)] public int DelaiSecondes { get; set; } = 15;

    /// <summary>
    /// Clients factices activés, par nom (ex. « Clients » : true).
    /// Un client sans endpoint dans l'API Core n'a qu'une implémentation factice :
    /// il doit être activé ici, sinon le démarrage échoue avec un message explicite.
    /// </summary>
    public Dictionary<string, bool> Factices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool EstFactice(string nom) => Factices.TryGetValue(nom, out var actif) && actif;
}
