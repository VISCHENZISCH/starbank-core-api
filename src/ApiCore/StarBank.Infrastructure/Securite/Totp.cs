using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace StarBank.Infrastructure.Securite;

/// <summary>
/// Mot de passe à usage unique basé sur le temps (RFC 6238 : HMAC-SHA-1, pas de 30 s, 6 chiffres)
/// et codage base32 (RFC 4648) du secret pour les applications d'authentification.
/// </summary>
public static class Totp
{
    public const int PasSecondes = 30;
    public const int Chiffres = 6;
    private const string AlphabetBase32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static long Pas(DateTimeOffset instant) => instant.ToUnixTimeSeconds() / PasSecondes;

    /// <summary>Code du pas donné (RFC 4226, troncature dynamique). <paramref name="chiffres"/> : 6 en production, 8 pour les vecteurs de la RFC.</summary>
    public static string Code(ReadOnlySpan<byte> secret, long pas, int chiffres = Chiffres)
    {
        Span<byte> compteur = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(compteur, pas);
        Span<byte> hmac = stackalloc byte[20];
        HMACSHA1.HashData(secret, compteur, hmac);

        var decalage = hmac[^1] & 0x0F;
        var binaire = BinaryPrimitives.ReadInt32BigEndian(hmac[decalage..]) & 0x7FFFFFFF;
        var modulo = 1;
        for (var i = 0; i < chiffres; i++) modulo *= 10;
        return (binaire % modulo).ToString().PadLeft(chiffres, '0');
    }

    /// <summary>
    /// Pas dont le code correspond (fenêtre ±1 pas autour de <paramref name="instant"/>), ou null.
    /// Un pas inférieur ou égal à <paramref name="dernierPas"/> est refusé (anti-rejeu).
    /// Toutes les comparaisons sont faites en temps constant et sans sortie anticipée.
    /// </summary>
    public static long? Verifier(ReadOnlySpan<byte> secret, string code, DateTimeOffset instant, long? dernierPas)
    {
        if (code.Length != Chiffres || !code.All(char.IsAsciiDigit)) return null;
        var saisi = Encoding.ASCII.GetBytes(code);
        var courant = Pas(instant);
        long? trouve = null;
        for (var pas = courant - 1; pas <= courant + 1; pas++)
        {
            var attendu = Encoding.ASCII.GetBytes(Code(secret, pas));
            if (CryptographicOperations.FixedTimeEquals(saisi, attendu) && (dernierPas is null || pas > dernierPas))
                trouve = pas;
        }
        return trouve;
    }

    public static string VersBase32(ReadOnlySpan<byte> octets)
    {
        var sb = new StringBuilder((octets.Length * 8 + 4) / 5);
        int tampon = 0, bits = 0;
        foreach (var b in octets)
        {
            tampon = (tampon << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(AlphabetBase32[(tampon >> (bits - 5)) & 31]);
                bits -= 5;
            }
            tampon &= (1 << bits) - 1;
        }
        if (bits > 0) sb.Append(AlphabetBase32[(tampon << (5 - bits)) & 31]);
        return sb.ToString();
    }

    public static byte[] DepuisBase32(string texte)
    {
        var resultat = new List<byte>();
        int tampon = 0, bits = 0;
        foreach (var c in texte.Where(c => c != '=' && c != ' '))
        {
            var valeur = AlphabetBase32.IndexOf(char.ToUpperInvariant(c));
            if (valeur < 0) throw new FormatException("Caractère base32 invalide.");
            tampon = (tampon << 5) | valeur;
            bits += 5;
            if (bits >= 8)
            {
                resultat.Add((byte)((tampon >> (bits - 8)) & 0xFF));
                bits -= 8;
                tampon &= (1 << bits) - 1;
            }
        }
        return [.. resultat];
    }
}
