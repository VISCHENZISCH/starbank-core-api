using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace StarBank.Application.Employes;

/// <summary>Jeton d'un lien de mot de passe : 32 octets au hasard. La base n'en garde que l'empreinte.</summary>
public static class LienMotDePasse
{
    /// <summary>Longueur d'un jeton écrit en base64url.</summary>
    public const int Longueur = 43;

    public static string Tirer() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>SHA-256 suffit : 256 bits au hasard ne se devinent pas, contrairement à un code court ou à un mot de passe.</summary>
    public static string Empreinte(string jeton) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(jeton)));
}
