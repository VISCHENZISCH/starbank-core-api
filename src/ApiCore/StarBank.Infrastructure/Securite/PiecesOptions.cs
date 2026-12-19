namespace StarBank.Infrastructure.Securite;

public sealed class PiecesOptions
{
    public const string Section = "Pieces";
    public const int TailleCleMin = 32;

    /// <summary>Clé HMAC en base64 (32 octets au moins) des empreintes de pièces. Jamais dans appsettings : user-secrets ou variable Pieces__Cle.</summary>
    public string Cle { get; set; } = string.Empty;

    public byte[] CleOctets() => Convert.FromBase64String(Cle);

    public static bool CleValide(string? cle)
    {
        if (string.IsNullOrWhiteSpace(cle)) return false;
        Span<byte> tampon = stackalloc byte[512];
        return Convert.TryFromBase64String(cle, tampon, out var n) && n >= TailleCleMin;
    }
}
