using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Guichet.Operations;

namespace StarBank.BackOffice.Guichet.Areas.Guichet.Pages;

/// <summary>Journal du jour du guichetier connecté : toutes ses opérations, filtrées par statut (?statut=executees|attente|rejetees).</summary>
public class JournalModel(IGuichetApi api, TimeProvider horloge, ILogger<JournalModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "statut")]
    public string? Statut { get; set; }

    public VueCaisse Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var filtre = VueCaisse.LireFiltre(Statut);
        var maintenant = horloge.GetUtcNow();
        try
        {
            var caisse = await api.LireCaisseAsync(new Guichetier(User.EmployeId(), User.Login()), HttpContext.RequestAborted);
            Vue = VueCaisse.Depuis(caisse, maintenant, filtre);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Journal du guichet indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueCaisse.Erreur(e, reference, DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime), filtre);
        }
        return Page();
    }
}
