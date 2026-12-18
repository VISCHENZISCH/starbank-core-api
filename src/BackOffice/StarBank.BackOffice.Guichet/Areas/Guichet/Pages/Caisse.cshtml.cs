using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Guichet.Operations;

namespace StarBank.BackOffice.Guichet.Areas.Guichet.Pages;

/// <summary>
/// Accueil du guichet : caisse du jour du guichetier connecté (opérations saisies, entrées, sorties, en attente),
/// espèces attendues en caisse, recherche d'un compte et accès direct au dépôt et au retrait.
/// </summary>
public class CaisseModel(IGuichetApi api, TimeProvider horloge, ILogger<CaisseModel> journal) : PageModel
{
    public VueCaisse Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var maintenant = horloge.GetUtcNow();
        try
        {
            var caisse = await api.LireCaisseAsync(new Guichetier(User.EmployeId(), User.Login()), HttpContext.RequestAborted);
            Vue = VueCaisse.Depuis(caisse, maintenant, null);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Caisse du jour indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueCaisse.Erreur(e, reference, DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime), null);
        }
        return Page();
    }
}
