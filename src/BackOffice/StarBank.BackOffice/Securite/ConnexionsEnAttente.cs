using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Cache;

namespace StarBank.BackOffice.Securite;

/// <summary>
/// Connexion en deux étapes : entre le mot de passe accepté et le code vérifié, le défi de l'API Core
/// (son jeton, et le secret à enrôler) reste côté serveur (5 min au plus). Le navigateur ne reçoit qu'un identifiant aléatoire, lié au poste.
/// </summary>
public sealed class ConnexionsEnAttente(CachePartage cache)
{
    public const string Cookie = "__Host-starbank-etape";
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(5);
    public const int EssaisMax = 5;

    private const string Famille = "connexion";
    private const string FamilleEssais = "connexion-essais";

    public sealed record Attente(Defi Defi, string AdresseIp);

    public async Task<string> OuvrirAsync(Defi defi, string adresseIp)
    {
        var id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        await cache.EcrireAsync(Famille, id, new Attente(defi, adresseIp), Duree);
        return id;
    }

    /// <summary>L'attente correspondant au cookie, ou null si elle a expiré ou vient d'un autre poste.</summary>
    public async Task<Attente?> LireAsync(string? id, string adresseIp) =>
        Plausible(id) && await cache.LireAsync<Attente>(Famille, id!) is { } attente && ReseauInterne.MemePoste(attente.AdresseIp, adresseIp)
            ? attente
            : null;

    /// <summary>Compte un code faux ; vrai tant qu'il reste des essais.</summary>
    public async Task<bool> CompterEchecAsync(string? id) =>
        Plausible(id) && await cache.CompterAsync(FamilleEssais, id!, Duree) < EssaisMax;

    public async Task FermerAsync(string? id)
    {
        if (!Plausible(id)) return;
        await cache.RetirerAsync(Famille, id!);
        await cache.RetirerAsync(FamilleEssais, id!);
    }

    /// <summary>L'identifiant vient d'un cookie : une valeur démesurée n'atteint pas le cache.</summary>
    private static bool Plausible(string? id) => id is { Length: > 0 and <= 64 };
}
