using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Clients;

/// <summary>
/// Mes clients (Liste-clients.dc.html) : filtres, recherche et pagination côté serveur.
/// Les filtres et la recherche passent par htmx (zone des résultats seule) ; sans JavaScript,
/// le même formulaire GET recharge la page. Le texte recherché n'est jamais écrit dans le journal.
/// </summary>
public class IndexModel(IClientsApi api, TimeProvider horloge, ILogger<IndexModel> journal) : PageModel
{
    public const string VueResultats = "_ResultatsClients";

    [BindProperty(SupportsGet = true, Name = "filtre")]
    public string? Filtre { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    /// <summary>« p » et non « page », réservé par Razor Pages au chemin de la page.</summary>
    [BindProperty(SupportsGet = true, Name = "p")]
    public int? NumeroPage { get; set; }

    public VueMesClients Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var filtre = VueMesClients.LireFiltre(Filtre);
        var texte = VueMesClients.NettoyerRecherche(Q);
        var page = Math.Max(1, NumeroPage ?? 1);

        try
        {
            var resultat = await api.ListerPortefeuilleAsync(User.EmployeId(),
                new RechercheClients(filtre, texte, page, VueMesClients.TaillePage), HttpContext.RequestAborted);
            Vue = VueMesClients.Depuis(resultat, filtre, texte, horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Portefeuille clients indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueMesClients.Erreur(e, reference, filtre, texte);
        }

        Htmx.VarierSelonHtmx(Response);
        return Htmx.AttendUnFragment(Request) ? Partial(VueResultats, Vue) : Page();
    }
}
