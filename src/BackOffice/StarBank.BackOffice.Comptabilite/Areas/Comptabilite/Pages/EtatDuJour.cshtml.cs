using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Comptabilite.Transactions;

namespace StarBank.BackOffice.Comptabilite.Areas.Comptabilite.Pages;

/// <summary>
/// État du jour : décisions d'une journée (aujourd'hui par défaut, jusqu'à 29 jours en arrière), synthèses
/// par opération et par comptable, rejets avec leur motif, et export CSV des mêmes décisions (?handler=Csv).
/// </summary>
public class EtatDuJourModel(ITransactionsEnAttenteApi api, TimeProvider horloge, ILogger<EtatDuJourModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "jour")]
    public string? Jour { get; set; }

    public VueEtatDuJour Vue { get; private set; } = null!;

    private Validateur Comptable => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync()
    {
        var maintenant = horloge.GetUtcNow();
        var jour = VueEtatDuJour.LireJour(Jour, maintenant);
        try
        {
            Vue = VueEtatDuJour.Depuis(await api.LireEtatDuJourAsync(Comptable, jour, HttpContext.RequestAborted), maintenant);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "État du jour indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueEtatDuJour.Erreur(e, reference, jour, maintenant);
        }
        return Page();
    }

    /// <summary>Téléchargement : en cas de panne, retour à la page (qui montre le bandeau d'erreur).</summary>
    public async Task<IActionResult> OnGetCsvAsync()
    {
        var jour = VueEtatDuJour.LireJour(Jour, horloge.GetUtcNow());
        try
        {
            var etat = await api.LireEtatDuJourAsync(Comptable, jour, HttpContext.RequestAborted);
            journal.LogInformation("Export de l'état du jour {Jour} par {Login} ({Nombre} décisions)", jour, User.Login(), etat.Decisions.Count);
            Response.Headers.CacheControl = "no-store";
            return File(VueEtatDuJour.Csv(etat), "text/csv; charset=utf-8", VueEtatDuJour.NomFichierCsv(jour));
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "Export de l'état du jour impossible (statut {Statut})", e.CodeAffiche);
            return Redirect(VueEtatDuJour.Adresse(jour));
        }
    }
}
