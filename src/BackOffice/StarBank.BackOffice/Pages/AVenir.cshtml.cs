using Microsoft.AspNetCore.Mvc.RazorPages;

namespace StarBank.BackOffice.Pages;

/// <summary>Cible des liens des maquettes vers des écrans qui ne font pas partie de cette livraison.</summary>
public class AVenirModel : PageModel
{
    public string Ecran { get; private set; } = "Cet écran";

    public void OnGet(string? ecran)
    {
        if (!string.IsNullOrWhiteSpace(ecran)) Ecran = ecran.Length > 60 ? ecran[..60] : ecran;
    }
}
