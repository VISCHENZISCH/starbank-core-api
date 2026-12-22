namespace StarBank.Application.Audit;

/// <summary>Clé des empreintes d'export du journal d'audit.</summary>
public sealed class AuditOptions
{
    public const string Section = "Audit";
    public const int TailleCleMin = 32;

    /// <summary>
    /// Clé HMAC en base64 (32 octets au moins) des exports du journal d'audit. Jamais dans appsettings ni en base :
    /// user-secrets ou variable Audit__CleEmpreinte. Qui écrit en base sans la détenir ne peut pas fabriquer un export
    /// reconnu authentique. La changer rend invérifiables les exports déjà produits avec l'ancienne.
    /// </summary>
    public string CleEmpreinte { get; set; } = string.Empty;

    public byte[] CleOctets() => Convert.FromBase64String(CleEmpreinte);

    public static bool CleValide(string? cle)
    {
        if (string.IsNullOrWhiteSpace(cle)) return false;
        Span<byte> tampon = stackalloc byte[512];
        return Convert.TryFromBase64String(cle, tampon, out var n) && n >= TailleCleMin;
    }
}
