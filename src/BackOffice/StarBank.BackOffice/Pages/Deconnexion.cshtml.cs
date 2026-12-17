using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace StarBank.BackOffice.Pages;

/// <summary>« Verrouiller le poste » : ferme la session (POST + antiforgery uniquement).</summary>
public class DeconnexionModel(ILogger<DeconnexionModel> journal) : PageModel
{
    public IActionResult OnGet() => LocalRedirect("/");

    public async Task<IActionResult> OnPostAsync()
    {
        journal.LogInformation("Poste verrouillé par {Login}", User.Identity?.Name);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return LocalRedirect("/Connexion");
    }
}
