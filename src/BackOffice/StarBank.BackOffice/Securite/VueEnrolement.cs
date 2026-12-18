using QRCoder;

namespace StarBank.BackOffice.Securite;

/// <summary>Enrôlement de l'application d'authentification : QR code et clé de saisie manuelle, calculés côté serveur.</summary>
public static class VueEnrolement
{
    private static readonly byte[] Sombre = [0, 0, 0, 255];
    private static readonly byte[] Clair = [255, 255, 255, 255];

    /// <summary>QR code de l'URI otpauth en PNG « data: » (la CSP autorise img-src data:). Le secret ne quitte jamais cette page.</summary>
    public static string QrCodeImage(string uriOtpauth)
    {
        using var donnees = QRCodeGenerator.GenerateQrCode(uriOtpauth, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(donnees).GetGraphic(8, Sombre, Clair);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }

    /// <summary>Clé groupée par 4 caractères (« JBSW Y3DP … ») pour une saisie manuelle.</summary>
    public static string CleGroupee(string secretBase32)
    {
        var propre = new string(secretBase32.Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();
        return string.Join(' ', propre.Chunk(4).Select(g => new string(g)));
    }
}
