using Microsoft.AspNetCore.Mvc.RazorPages;
using StarBank.BackOffice.Navigation;

namespace StarBank.BackOffice.Pages;

/// <summary>Ce qui attend l'employé dans ses modules : les pastilles du menu, réunies et dites en toutes lettres.</summary>
public class NotificationsModel(ConstructeurMenu constructeur) : PageModel
{
    public IReadOnlyList<AnnonceVue> Annonces { get; private set; } = [];
    public IReadOnlyList<string> Illisibles { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var menu = await constructeur.ConstruireAsync(HttpContext, zoneCourante: null);
        (Annonces, Illisibles) = (menu.Annonces, menu.AnnoncesIllisibles);
    }
}
