using System.ComponentModel.DataAnnotations;

namespace StarBank.Api.Securite;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    /// <summary>Clé HMAC en base64, au moins 32 octets. Jamais dans appsettings : user-secrets ou variable Jwt__Cle.</summary>
    [Required] public string Cle { get; set; } = string.Empty;
    public string Emetteur { get; set; } = "starbank-core";
    public string Audience { get; set; } = "starbank-core";
    [Range(5, 720)] public int DureeMinutes { get; set; } = 60;

    public byte[] CleOctets() => Convert.FromBase64String(Cle);

    public static bool CleValide(string cle)
    {
        Span<byte> tampon = stackalloc byte[512];
        return Convert.TryFromBase64String(cle, tampon, out var n) && n >= 32;
    }
}
