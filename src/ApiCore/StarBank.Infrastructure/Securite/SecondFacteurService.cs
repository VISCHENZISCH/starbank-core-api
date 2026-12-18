using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using StarBank.Application.Auth;

namespace StarBank.Infrastructure.Securite;

/// <summary>
/// Secrets TOTP de 20 octets tirés au hasard et stockés chiffrés en AES-256-GCM
/// (nonce 12 octets, puis tag 16 octets, puis texte chiffré).
/// </summary>
public sealed class SecondFacteurService(IOptions<SecondFacteurOptions> options, TimeProvider horloge) : ISecondFacteurService
{
    private const int TailleSecret = 20;
    private const int TailleNonce = 12;
    private const int TailleTag = 16;

    public SecretGenere NouveauSecret(string login)
    {
        var secret = RandomNumberGenerator.GetBytes(TailleSecret);
        var base32 = Totp.VersBase32(secret);
        var emetteur = Uri.EscapeDataString(options.Value.Emetteur);
        var uri = $"otpauth://totp/{emetteur}:{Uri.EscapeDataString(login)}?secret={base32}" +
                  $"&issuer={emetteur}&digits={Totp.Chiffres}&period={Totp.PasSecondes}";
        var chiffre = Chiffrer(secret);
        CryptographicOperations.ZeroMemory(secret);
        return new SecretGenere(chiffre, base32, uri);
    }

    public long? Verifier(byte[] secretChiffre, string code, long? dernierPas)
    {
        var secret = Dechiffrer(secretChiffre);
        if (secret is null) return null;
        try { return Totp.Verifier(secret, code, horloge.GetUtcNow(), dernierPas); }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    public byte[]? Dechiffrer(byte[] secretChiffre)
    {
        if (secretChiffre.Length < TailleNonce + TailleTag) return null;
        var nonce = secretChiffre.AsSpan(0, TailleNonce);
        var tag = secretChiffre.AsSpan(TailleNonce, TailleTag);
        var texte = secretChiffre.AsSpan(TailleNonce + TailleTag);
        var clair = new byte[texte.Length];
        try
        {
            using var aes = new AesGcm(options.Value.CleOctets(), TailleTag);
            aes.Decrypt(nonce, texte, tag, clair);
            return clair;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private byte[] Chiffrer(byte[] clair)
    {
        var resultat = new byte[TailleNonce + TailleTag + clair.Length];
        var nonce = resultat.AsSpan(0, TailleNonce);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(options.Value.CleOctets(), TailleTag);
        aes.Encrypt(nonce, clair, resultat.AsSpan(TailleNonce + TailleTag), resultat.AsSpan(TailleNonce, TailleTag));
        return resultat;
    }
}
