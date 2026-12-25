using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StarBank.BackOffice.Avatars;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Pages;

/// <summary>Réglages personnels, pour tous les métiers : l'employé choisit son image ou envoie sa photo.</summary>
public class MesParametresModel(ServiceAvatars avatars, ILogger<MesParametresModel> journal) : PageModel
{
    /// <summary>Même limite que l'API Core. Le navigateur recadre et allège la photo avant l'envoi (js/photo.js).</summary>
    public const int OctetsMax = 600 * 1024;

    public string? Erreur { get; private set; }

    /// <summary>Dessin affiché en ce moment ; null quand c'est la photo de l'employé.</summary>
    public string? DessinActuel { get; private set; }

    private bool Administrateur => User.Role() == RolesApi.Administrateur;

    /// <summary>L'image du statut d'abord, pour y revenir, puis les dessins de nature.</summary>
    public IEnumerable<Dessin> Choix => Dessins.Tous.Prepend(Dessins.ParDefaut(Administrateur));

    public Task OnGetAsync(CancellationToken ct) => LireAsync(ct);

    public Task<IActionResult> OnPostDessinAsync(string? dessin, CancellationToken ct) =>
        Choix.FirstOrDefault(d => d.Nom == dessin) is { } choisi
            ? EnregistrerAsync(() => avatars.ChoisirDessinAsync(User.EmployeId(), choisi, ct), "Votre image a été changée.", ct)
            : RefuserAsync("Ce dessin n'existe pas. Choisissez-en un dans la liste.", ct);

    public async Task<IActionResult> OnPostPhotoAsync(IFormFile? photo, CancellationToken ct)
    {
        if (photo is null || photo.Length == 0) return await RefuserAsync("Choisissez d'abord une photo.", ct);
        if (photo.Length > OctetsMax) return await RefuserAsync("La photo dépasse 600 Ko. Choisissez une image plus légère.", ct);
        using var tampon = new MemoryStream();
        await photo.CopyToAsync(tampon, ct);
        return await EnregistrerAsync(() => avatars.EnvoyerPhotoAsync(User.EmployeId(), tampon.ToArray(), ct), "Votre photo a été enregistrée.", ct);
    }

    private async Task<IActionResult> EnregistrerAsync(Func<Task> action, string confirmation, CancellationToken ct)
    {
        try
        {
            await action();
        }
        catch (ApiCoreException e)
        {
            if (!e.EstRefusMetier) journal.LogError(e, "Image de l'employé non enregistrée");
            return await RefuserAsync(e.EstRefusMetier && e.Probleme?.Detail is { } detail
                ? detail : "L'enregistrement n'a pas abouti. Réessayez dans un instant.", ct);
        }
        TempData[Toast.Cle] = confirmation;
        return RedirectToPage();
    }

    private async Task<IActionResult> RefuserAsync(string message, CancellationToken ct)
    {
        Erreur = message;
        await LireAsync(ct);
        return Page();
    }

    private async Task LireAsync(CancellationToken ct)
    {
        var image = await avatars.LireAsync(User.EmployeId(), Administrateur, ct);
        DessinActuel = image.Photo is null ? image.Dessin.Nom : null;
    }
}
