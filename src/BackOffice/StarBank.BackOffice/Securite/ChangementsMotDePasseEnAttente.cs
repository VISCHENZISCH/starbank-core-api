using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using StarBank.BackOffice.Commun.ApiCore.Auth;

namespace StarBank.BackOffice.Securite;

/// <summary>
/// Employé dont le mot de passe est provisoire : mot de passe et second facteur ont réussi, mais aucune session de
/// back-office n'est ouverte. Le jeton provisoire de l'API Core (qui n'ouvre que le changement du mot de passe) reste
/// côté serveur, 10 minutes au plus ; le navigateur ne reçoit qu'un identifiant aléatoire lié au poste, qui ne donne accès
/// à aucune autre page.
/// </summary>
public sealed class ChangementsMotDePasseEnAttente(IMemoryCache cache)
{
    public const string Cookie = "__Host-starbank-mdp";
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(10);
    public const int EssaisMax = 5;

    public sealed class Attente(Authentification authentification, string adresseIp)
    {
        private int essais;
        public string Jeton { get; } = authentification.Jeton;
        public EmployeApi Employe { get; } = authentification.Employe;
        public string AdresseIp { get; } = adresseIp;

        /// <summary>Compte un ancien mot de passe faux ; vrai tant qu'il reste des essais.</summary>
        public bool CompterEchec() => Interlocked.Increment(ref essais) < EssaisMax;
    }

    public string Ouvrir(Authentification authentification, string adresseIp)
    {
        var id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        cache.Set(Cle(id), new Attente(authentification, adresseIp),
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

    private static string Cle(string id) => "sb:mdp-provisoire:" + id;
}
