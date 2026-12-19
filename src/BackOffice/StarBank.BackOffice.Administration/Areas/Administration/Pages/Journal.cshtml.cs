using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>
/// Journal d'audit : période, filtre, recherche et pagination côté serveur (htmx, sinon formulaire GET) ;
/// export XML vérifiable des mêmes entrées (?handler=Export, fichier de l'API Core livré tel quel), tracé dans le journal applicatif sans le texte recherché.
/// </summary>
public class JournalModel(IAdministrationApi api, ILogger<JournalModel> journal) : PageModel
{
    public const string VueResultats = "_ResultatsJournal";
    public const string HorsZone = "sb:hors-zone";

    [BindProperty(SupportsGet = true, Name = "periode")] public string? Periode { get; set; }
    [BindProperty(SupportsGet = true, Name = "filtre")] public string? Filtre { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? NumeroPage { get; set; }

    public VueJournalAudit Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var periode = VueJournalAudit.LirePeriode(Periode);
        var filtre = VueJournalAudit.LireFiltre(Filtre);
        var texte = VueJournalAudit.NettoyerRecherche(Q);
        var page = Math.Max(1, NumeroPage ?? 1);
        var fragment = Htmx.AttendUnFragment(Request);
        try
        {
            var resultat = await api.RechercherAuditAsync(new RechercheAudit(periode, filtre, texte, page, VueJournalAudit.TaillePage), HttpContext.RequestAborted);
            Vue = VueJournalAudit.Depuis(resultat, periode, filtre, texte);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Journal d'audit indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueJournalAudit.Erreur(e, reference, periode, filtre, texte);
        }

        Htmx.VarierSelonHtmx(Response);
        if (!fragment) return Page();
        var partielle = Partial(VueResultats, Vue);
        partielle.ViewData[HorsZone] = true;
        return partielle;
    }

    /// <summary>
    /// Téléchargement du fichier d'export de l'API Core, livré octet pour octet (l'API en a enregistré l'empreinte : le fichier
    /// ne doit jamais être réécrit). En cas de panne, retour à la page (qui montre le bandeau d'erreur).
    /// </summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var periode = VueJournalAudit.LirePeriode(Periode);
        var filtre = VueJournalAudit.LireFiltre(Filtre);
        var texte = VueJournalAudit.NettoyerRecherche(Q);
        try
        {
            var export = await api.ExporterAuditAsync(new RechercheAudit(periode, filtre, texte, 1, VueJournalAudit.TaillePage), HttpContext.RequestAborted);
            journal.LogInformation("Export du journal d'audit par {Login} ({Octets} octets, période {Periode})", User.Login(), export.Contenu.Length, VueJournalAudit.Code(periode));
            Response.Headers.CacheControl = "no-store";
            return File(export.Contenu, "application/xml; charset=utf-8", export.NomFichier);
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "Export du journal d'audit impossible (statut {Statut})", e.CodeAffiche);
            return Redirect(VueJournalAudit.Adresse(periode, filtre, texte, 1));
        }
    }
}
