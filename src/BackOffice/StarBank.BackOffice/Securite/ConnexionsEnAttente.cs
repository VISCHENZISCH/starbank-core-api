using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using StarBank.BackOffice.Commun.ApiCore.Auth;

namespace StarBank.BackOffice.Securite;

/// <summary>
/// Connexion en deux étapes : entre le mot de passe accepté et le code vérifié, le défi de l'API Core
/// (son jeton, et le secret à enrôler) reste côté serveur (5 min au plus). Le navigateur ne reçoit qu'un identifiant aléatoire, lié au poste.
/// </summary>
public sealed class ConnexionsEnAttente(IMemoryCache cache)
{
    public const string Cookie = "__Host-starbank-etape";
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(5);
    public const int EssaisMax = 5;

    public sealed class Attente(Defi defi, string adresseIp)
    {
        private int essais;
        public Defi Defi { get; } = defi;
        public string AdresseIp { get; } = adresseIp;

        /// <summary>Compte un code faux ; vrai tant qu'il reste des essais.</summary>
        public bool CompterEchec() => Interlocked.Increment(ref essais) < EssaisMax;
    }

    public string Ouvrir(Defi defi, string adresseIp)
    {
        var id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        cache.Set(Cle(id), new Attente(defi, adresseIp),
            new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Duree });
        return id;
    }

    /// <summary>L'attente correspondant au cookie, ou null si elle a expiré ou vient d'un autre poste.</summary>
    public Attente? Lire(string? id, string adresseIp) =>
        !string.IsNullOrEmpty(id) && id.Length <= 64 && cache.TryGetValue(Cle(id), out Attente? attente) && ReseauInterne.MemePoste(attente!.AdresseIp, adresseIp)
            ? attente
            : null;

    public void Fermer(string? id)
    {
        if (!string.IsNullOrEmpty(id)) cache.Remove(Cle(id));
    }

    private static string Cle(string id) => "sb:connexion:" + id;
}
