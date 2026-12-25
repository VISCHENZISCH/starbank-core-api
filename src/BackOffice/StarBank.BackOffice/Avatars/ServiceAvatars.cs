using Microsoft.Extensions.Caching.Memory;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Avatars;
using StarBank.BackOffice.Commun.Composants;

namespace StarBank.BackOffice.Avatars;

/// <summary>
/// Image d'un employé. La liste des choix et les photos restent un moment en mémoire : une page de dix employés ne fait pas dix
/// appels à l'API Core, ni dix lignes dans son journal d'audit. Une panne de l'API montre le dessin par défaut, jamais une image cassée.
/// </summary>
public sealed class ServiceAvatars(IAvatarsApi api, IMemoryCache memoire, ILogger<ServiceAvatars> journal)
{
    private const string CleListe = "avatars";
    private static readonly SemaphoreSlim Verrou = new(1, 1);

    /// <summary>Ce qu'il faut montrer : la photo si elle existe, sinon le dessin.</summary>
    public sealed record Image(Dessin Dessin, PhotoEmploye? Photo, Guid Version);

    public async Task<Image> LireAsync(Guid employeId, bool administrateur, CancellationToken ct)
    {
        var parDefaut = new Image(Dessins.ParDefaut(administrateur), null, Guid.Empty);
        if (!(await ListerAsync(ct)).TryGetValue(employeId, out var choix)) return parDefaut;
        if (choix.Dessin is not null) return parDefaut with { Dessin = Dessins.Trouver(choix.Dessin) ?? parDefaut.Dessin };
        try
        {
            var photo = await memoire.GetOrCreateAsync(("photo", employeId, choix.Version), e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
                return api.LirePhotoAsync(employeId, ct);
            });
            return parDefaut with { Photo = photo, Version = choix.Version };
        }
        catch (ApiCoreException e)
        {
            journal.LogWarning(e, "Photo de l'employé {EmployeId} illisible", employeId);
            return parDefaut;
        }
    }

    public async Task ChoisirDessinAsync(Guid moi, Dessin dessin, CancellationToken ct)
    {
        await api.ChoisirDessinAsync(moi, dessin.Nom, ct);
        memoire.Remove(CleListe);
    }

    public async Task EnvoyerPhotoAsync(Guid moi, byte[] contenu, CancellationToken ct)
    {
        await api.EnvoyerPhotoAsync(moi, contenu, ct);
        memoire.Remove(CleListe);
    }

    private async Task<IReadOnlyDictionary<Guid, ChoixAvatar>> ListerAsync(CancellationToken ct)
    {
        if (memoire.TryGetValue(CleListe, out IReadOnlyDictionary<Guid, ChoixAvatar>? connue)) return connue!;
        await Verrou.WaitAsync(ct); // les images d'une page arrivent ensemble : une seule lit la liste
        try
        {
            if (memoire.TryGetValue(CleListe, out connue)) return connue!;
            var duree = TimeSpan.FromMinutes(1);
            try
            {
                connue = (await api.ListerAsync(ct)).ToDictionary(a => a.EmployeId);
            }
            catch (ApiCoreException e)
            {
                journal.LogWarning(e, "Images des employés illisibles : dessins par défaut");
                connue = new Dictionary<Guid, ChoixAvatar>();
                duree = TimeSpan.FromSeconds(30);
            }
            return memoire.Set(CleListe, connue, duree);
        }
        finally
        {
            Verrou.Release();
        }
    }
}

public static class RouteAvatars
{
    /// <summary>
    /// GET /avatars/{id} : la photo de l'employé, ou une redirection vers son dessin. Réservé aux employés connectés (policy de repli).
    /// « administrateur » ne sert qu'à choisir l'image par défaut : l'écran connaît déjà le métier, pas besoin de le demander à l'API.
    /// </summary>
    public static void MapperAvatars(this IEndpointRouteBuilder app) =>
        app.MapGet("/avatars/{id:guid}", async (Guid id, ServiceAvatars avatars, HttpContext contexte, bool administrateur = false) =>
        {
            var image = await avatars.LireAsync(id, administrateur, contexte.RequestAborted);
            // Revérifiée à chaque affichage (304 si rien n'a changé) : une nouvelle photo se voit tout de suite.
            contexte.Response.Headers.CacheControl = "private, no-cache";
            return image.Photo is { } photo
                ? Results.File(photo.Contenu, photo.Type, entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{image.Version:N}\""))
                : Results.Redirect(image.Dessin.Url);
        });
}
