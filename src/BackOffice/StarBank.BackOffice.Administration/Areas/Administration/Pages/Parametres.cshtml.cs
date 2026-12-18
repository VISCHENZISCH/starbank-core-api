using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

public sealed record GroupeParametres(string Categorie, IReadOnlyList<ParametreBanque> Lignes);

/// <summary>Paramètres de la banque en lecture seule, par catégorie, avec l'origine de chaque règle.</summary>
public class ParametresModel(IAdministrationApi api, ILogger<ParametresModel> journal) : PageModel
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

    public async Task<IActionResult> OnGetAsync()
    {
        try
        {
            var liste = await api.LireParametresAsync(HttpContext.RequestAborted);
            Groupes = liste.GroupBy(p => p.Categorie).Select(g => new GroupeParametres(g.Key, g.ToList())).ToList();
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Paramètres indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = StarBank.BackOffice.Administration.Supervision.VueTableauDeBordAdmin.MessageErreurApi(e);
        }
        return Page();
    }
}
