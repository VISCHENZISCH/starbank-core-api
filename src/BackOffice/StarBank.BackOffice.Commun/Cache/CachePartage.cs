using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace StarBank.BackOffice.Commun.Cache;

/// <summary>
/// Cache du back-office. Il contient des jetons et des photos : chaque valeur est chiffrée avec les clés du back-office, qui
/// ne sont jamais dans Redis, et liée à sa clé. Les identifiants (celui d'un cookie, par exemple) n'y figurent que hachés.
/// Une valeur illisible compte comme absente.
/// </summary>
public sealed class CachePartage(IMagasinCache magasin, IDataProtectionProvider protection)
{
    public async Task<T?> LireAsync<T>(string famille, string id) where T : class
    {
        var cle = Cle(famille, id);
        if (await magasin.LireAsync(cle) is not { } chiffre) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(Protecteur(cle).Unprotect(chiffre));
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            await magasin.RetirerAsync(cle);
            return null;
        }
    }

    public Task EcrireAsync<T>(string famille, string id, T valeur, TimeSpan duree) where T : class
    {
        var cle = Cle(famille, id);
        return magasin.EcrireAsync(cle, Protecteur(cle).Protect(JsonSerializer.SerializeToUtf8Bytes(valeur)), duree);
    }

    public Task RetirerAsync(string famille, string id) => magasin.RetirerAsync(Cle(famille, id));

    /// <summary>Compteur (essais manqués) : renvoie le nouveau total. Il s'efface après <paramref name="duree"/> sans appel.</summary>
    public Task<long> CompterAsync(string famille, string id, TimeSpan duree) => magasin.CompterAsync(Cle(famille, id), duree);

    private static string Cle(string famille, string id) =>
        $"starbank:{famille}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)))}";

    private IDataProtector Protecteur(string cle) => protection.CreateProtector("StarBank.BackOffice.Cache", cle);
}
