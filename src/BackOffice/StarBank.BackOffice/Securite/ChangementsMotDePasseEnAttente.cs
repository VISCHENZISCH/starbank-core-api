using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Cache;

namespace StarBank.BackOffice.Securite;

/// <summary>
/// Employé dont le mot de passe est provisoire : mot de passe et second facteur ont réussi, mais aucune session de
/// back-office n'est ouverte. Le jeton provisoire de l'API Core (qui n'ouvre que le changement du mot de passe) reste
/// côté serveur, 10 minutes au plus ; le navigateur ne reçoit qu'un identifiant aléatoire lié au poste, qui ne donne accès
/// à aucune autre page.
/// </summary>
public sealed class ChangementsMotDePasseEnAttente(CachePartage cache)
{
    public const string Cookie = "__Host-starbank-mdp";
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(10);
    public const int EssaisMax = 5;

    private const string Famille = "mdp-provisoire";
    private const string FamilleEssais = "mdp-provisoire-essais";

    public sealed record Attente(string Jeton, EmployeApi Employe, string AdresseIp);

    public async Task<string> OuvrirAsync(Authentification authentification, string adresseIp)
    {
        var id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        await cache.EcrireAsync(Famille, id, new Attente(authentification.Jeton, authentification.Employe, adresseIp), Duree);
        return id;
    }

    /// <summary>L'attente correspondant au cookie, ou null si elle a expiré ou vient d'un autre poste.</summary>
    public async Task<Attente?> LireAsync(string? id, string adresseIp) =>
        Plausible(id) && await cache.LireAsync<Attente>(Famille, id!) is { } attente && ReseauInterne.MemePoste(attente.AdresseIp, adresseIp)
            ? attente
            : null;

    /// <summary>Compte un ancien mot de passe faux ; vrai tant qu'il reste des essais.</summary>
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
