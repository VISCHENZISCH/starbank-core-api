using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;
using StarBank.BackOffice.RH.Employes;

namespace StarBank.BackOffice.RH.Areas.RH.Pages.Employes;

/// <summary>
/// Employés : filtres par métier, recherche (nom, matricule, identifiant) et pagination.
/// htmx ne remplace que la zone des résultats ; sans JavaScript, le formulaire GET recharge la page.
/// </summary>
public class IndexModel(IEmployesApi api, IOptions<ConfigurationPostes> postes, TimeProvider horloge, ILogger<IndexModel> journal) : PageModel
{
    public const string VueResultats = "_ResultatsEmployes";

    [BindProperty(SupportsGet = true, Name = "filtre")] public string? Filtre { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? NumeroPage { get; set; }

    public VueEmployes Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var filtre = VueEmployes.LireFiltre(Filtre);
        var texte = VueEmployes.NettoyerRecherche(Q);
        try
        {
            var tous = await api.ListerAsync(HttpContext.RequestAborted);
            Vue = VueEmployes.Depuis(tous, filtre, texte, Math.Max(1, NumeroPage ?? 1), horloge.GetUtcNow(), postes.Value);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Liste des employés indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueEmployes.Erreur(e, reference, filtre, texte);
        }
        Htmx.VarierSelonHtmx(Response);
        return Htmx.AttendUnFragment(Request) ? Partial(VueResultats, Vue) : Page();
    }
}
