using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Comptabilite.Transactions;

namespace StarBank.BackOffice.Comptabilite.Areas.Comptabilite.Pages;

/// <summary>
/// Historique des décisions de la comptabilité : période, filtre, recherche et pagination côté serveur.
/// Les changements passent par htmx (résultats, et chiffres clés hors de la zone par hx-swap-oob) ;
/// sans JavaScript, le même formulaire GET recharge la page. ?detail=… ouvre une fenêtre avec le motif complet.
/// Le texte recherché n'est jamais écrit dans le journal.
/// </summary>
public class HistoriqueModel(ITransactionsEnAttenteApi api, TimeProvider horloge, ILogger<HistoriqueModel> journal) : PageModel
{
    public const string VueResultats = "_ResultatsHistorique";

    /// <summary>Clé de ViewData : les chiffres clés sont rendus hors de la zone (réponse htmx).</summary>
    public const string HorsZone = "sb:hors-zone";

    [BindProperty(SupportsGet = true, Name = "periode")]
    public string? Periode { get; set; }

    [BindProperty(SupportsGet = true, Name = "decision")]
    public string? Decision { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    [BindProperty(SupportsGet = true, Name = "p")]
    public int? NumeroPage { get; set; }

    [BindProperty(SupportsGet = true, Name = "detail")]
    public Guid? DetailId { get; set; }

    public VueHistorique Vue { get; private set; } = null!;
    public DetailHistoriqueVue? Detail { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var periode = VueHistorique.LirePeriode(Periode);
        var filtre = VueHistorique.LireFiltre(Decision);
        var texte = VueHistorique.NettoyerRecherche(Q);
        var page = Math.Max(1, NumeroPage ?? 1);
        var comptable = new Validateur(User.EmployeId(), User.Login());
        var maintenant = horloge.GetUtcNow();
        var fragment = Htmx.AttendUnFragment(Request);

        try
        {
            var resultat = await api.ListerHistoriqueAsync(comptable,
                new RechercheHistorique(periode, filtre, texte, page, VueHistorique.TaillePage), HttpContext.RequestAborted);
            Vue = VueHistorique.Depuis(resultat, periode, filtre, texte, maintenant);
            if (!fragment && DetailId is { } id && await api.LireDecisionAsync(comptable, id, HttpContext.RequestAborted) is { } d)
                Detail = VueHistorique.Detail(d, maintenant);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Historique des décisions indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueHistorique.Erreur(e, reference, periode, filtre, texte);
        }

        Htmx.VarierSelonHtmx(Response);
        if (!fragment) return Page();
        var partielle = Partial(VueResultats, Vue);
        partielle.ViewData[HorsZone] = true;
        return partielle;
    }
}
