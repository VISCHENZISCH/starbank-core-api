using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Conseil.Comptes;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Comptes;

/// <summary>
/// Comptes du portefeuille : filtres par type et par statut, recherche et pagination côté serveur.
/// Comme « Mes clients », htmx ne remplace que la zone des résultats ; sans JavaScript, le formulaire GET recharge la page.
/// </summary>
public class IndexModel(IClientsApi api, TimeProvider horloge, ILogger<IndexModel> journal) : PageModel
{
    public const string VueResultats = "_ResultatsComptes";

    [BindProperty(SupportsGet = true, Name = "type")] public string? Type { get; set; }
    [BindProperty(SupportsGet = true, Name = "statut")] public string? Statut { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? NumeroPage { get; set; }

    public VueComptes Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var type = VueComptes.LireType(Type);
        var statut = VueComptes.LireStatut(Statut);
        var texte = VueMesClients.NettoyerRecherche(Q);
        var page = Math.Max(1, NumeroPage ?? 1);

        try
        {
            var r = await api.ListerComptesAsync(User.EmployeId(), new RechercheComptes(type, statut, texte, page, VueComptes.TaillePage), HttpContext.RequestAborted);
            Vue = VueComptes.Depuis(r, type, statut, texte, horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Comptes du portefeuille indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueComptes.Erreur(e, reference, type, statut, texte);
        }

        Htmx.VarierSelonHtmx(Response);
        return Htmx.AttendUnFragment(Request) ? Partial(VueResultats, Vue) : Page();
    }
}
