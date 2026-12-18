using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>Tableau de bord de l'administrateur : statistiques, sessions ouvertes, échecs de connexion récents.</summary>
public class TableauDeBordModel(IAdministrationApi api, IOptions<ConfigurationPostes> postes, TimeProvider horloge, ILogger<TableauDeBordModel> journal) : PageModel
{
    public VueTableauDeBordAdmin Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var maintenant = horloge.GetUtcNow();
        try
        {
            var ct = HttpContext.RequestAborted;
            var stats = await api.LireStatistiquesAsync(ct);
            var sessions = await api.ListerSessionsAsync(ct);
            var echecs = await api.ListerEchecsConnexionAsync(maintenant.AddHours(-24), ct);
            Vue = VueTableauDeBordAdmin.Depuis(stats, sessions, echecs, postes.Value, maintenant);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Tableau de bord d'administration indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueTableauDeBordAdmin.Erreur(e, reference);
        }
        return Page();
    }
}
