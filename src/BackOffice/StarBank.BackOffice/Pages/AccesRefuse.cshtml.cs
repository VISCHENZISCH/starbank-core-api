using Microsoft.AspNetCore.Mvc.RazorPages;

namespace StarBank.BackOffice.Pages;

public class AccesRefuseModel(ILogger<AccesRefuseModel> journal) : PageModel
{
    public void OnGet(string? retour)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        journal.LogWarning("Accès refusé à {Ressource} pour {Login}", retour, User.Identity?.Name);
    }
}
