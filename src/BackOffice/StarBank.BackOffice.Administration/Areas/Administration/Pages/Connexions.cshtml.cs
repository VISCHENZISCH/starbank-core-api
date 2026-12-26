using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>Connexions des employés sur sept jours : lecture seule.</summary>
public class ConnexionsModel(IAdministrationApi api, TimeProvider horloge, ILogger<ConnexionsModel> journal) : PageModel
{
    public VueConnexions Vue { get; private set; } = null!;

    public async Task OnGetAsync()
    {
        try
        {
            Vue = VueConnexions.Depuis(await api.LireConnexionsAsync(HttpContext.RequestAborted), horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Connexions des employés indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueConnexions.Erreur(e, reference);
        }
    }
}
