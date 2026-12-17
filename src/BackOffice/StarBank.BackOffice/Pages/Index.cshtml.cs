using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Navigation;

namespace StarBank.BackOffice.Pages;

/// <summary>
/// Tableau de bord. Il n'existe que pour le conseiller (maquette Tableau-de-bord) :
/// les autres rôles sont redirigés vers la page d'accueil de leur premier module.
/// </summary>
public class IndexModel(ConstructeurMenu menu, IAuthorizationService autorisation) : PageModel
{
    public async Task<IActionResult> OnGetAsync()
    {
        if (!(await autorisation.AuthorizeAsync(User, NomsPolicies.Conseiller)).Succeeded)
        {
            var premier = (await menu.ModulesAccessiblesAsync(HttpContext)).FirstOrDefault();
            return premier is null ? RedirectToPage("/AccesRefuse") : LocalRedirect(premier.UrlAccueil);
        }
        return Page();
    }
}
