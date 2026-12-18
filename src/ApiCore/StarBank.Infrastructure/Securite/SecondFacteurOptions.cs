namespace StarBank.Infrastructure.Securite;

public sealed class SecondFacteurOptions
{
    public const string Section = "SecondFacteur";
    public const int TailleCle = 32;

    /// <summary>Clé AES-256 en base64 (32 octets exactement) qui chiffre les secrets TOTP. Jamais dans appsettings : user-secrets ou variable SecondFacteur__Cle.</summary>
    public string Cle { get; set; } = string.Empty;

    /// <summary>Nom affiché dans l'application d'authentification.</summary>
    public string Emetteur { get; set; } = "StarBank";

    public byte[] CleOctets() => Convert.FromBase64String(Cle);

    public static bool CleValide(string cle)
    {
        Span<byte> tampon = stackalloc byte[256];
        return Convert.TryFromBase64String(cle, tampon, out var n) && n == TailleCle;
    }
}
