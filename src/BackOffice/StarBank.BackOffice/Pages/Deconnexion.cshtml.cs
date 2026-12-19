using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StarBank.BackOffice.Commun.ApiCore.Auth;

namespace StarBank.BackOffice.Pages;

/// <summary>
/// « Verrouiller le poste » : ferme la session dans l'API Core puis efface le cookie (POST + antiforgery uniquement).
/// Une API injoignable n'empêche pas la déconnexion locale (voir <see cref="DeconnexionEmploye"/>).
/// </summary>
public class DeconnexionModel(IDeconnexionApi api, ILogger<DeconnexionModel> journal) : PageModel
{
    public IActionResult OnGet() => LocalRedirect("/");

    public async Task<IActionResult> OnPostAsync()
    {
        journal.LogInformation("Poste verrouillé par {Login}", User.Identity?.Name);
        await DeconnexionEmploye.DeconnecterAsync(HttpContext, api, journal);
        return LocalRedirect("/Connexion");
    }
}
