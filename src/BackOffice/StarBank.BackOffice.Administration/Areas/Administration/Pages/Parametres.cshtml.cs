using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>Paramètres de la banque en lecture seule, par catégorie, avec l'origine de chaque règle.</summary>
public class ParametresModel(IAdministrationApi api, IOptions<ConfigurationPostes> postes, IEnumerable<ReglageBackOffice> reglages,
    ILogger<ParametresModel> journal) : PageModel
{
    public IReadOnlyList<GroupeParametres> Groupes { get; private set; } = [];
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    public string Origine(OrigineParametre o) => o switch
    {
        OrigineParametre.ApiCore => "Appliqué par l'API Core",
        OrigineParametre.BackOffice => "Appliqué par le back-office",
        _ => "Non appliqué par l'API Core",
    };

    public string Source(SourceParametre s) => s == SourceParametre.Configuration ? "Modifiable dans la configuration" : "Fixé dans le code";

    public async Task<IActionResult> OnGetAsync()
    {
        try
        {
            var liste = await api.LireParametresAsync(HttpContext.RequestAborted);
            Groupes = VueParametres.Fusionner(liste, VueParametres.DuBackOffice(postes.Value, reglages));
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Paramètres indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = VueTableauDeBordAdmin.MessageErreurApi(e);
        }
        return Page();
    }
}
