using Microsoft.Extensions.Configuration;
using StarBank.Infrastructure.Securite;

namespace StarBank.Infrastructure.Portail;

/// <summary>
/// Liaison avec l'espace client (flux 5). Facultative : sans ses deux réglages, CoreSync ne tourne pas et l'API marche comme avant.
/// Avec un seul des deux, l'API refuse de démarrer : c'est un oubli.
/// </summary>
public sealed class PortailOptions
{
    public const string Section = "Portail";
    public const string Connexion = "Portail";

    /// <summary>Clé HMAC en base64 (32 octets au moins) des codes d'activation, la même que celle du portail et réservée à cet usage.</summary>
    public string? CleCodes { get; set; }

    public bool CleValide() => string.IsNullOrWhiteSpace(CleCodes) || PiecesOptions.CleValide(CleCodes);

    /// <summary>Vrai si l'espace client est relié.</summary>
    public static bool EstRelie(IConfiguration configuration)
    {
        var base_ = !string.IsNullOrWhiteSpace(configuration.GetConnectionString(Connexion));
        var cle = !string.IsNullOrWhiteSpace(configuration[$"{Section}:{nameof(CleCodes)}"]);
        return base_ == cle
            ? base_
            : throw new InvalidOperationException("Espace client : ConnectionStrings:Portail et Portail:CleCodes vont ensemble. Renseignez les deux, ou aucun.");
    }
}
