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
/// Rapprochements : le dernier relevé de la compensation ou du correspondant, ligne à ligne avec les écritures de la banque.
/// Source, statut et recherche passent par htmx comme l'historique (résultats, et chiffres clés par hx-swap-oob) ;
/// sans JavaScript, le même formulaire GET recharge la page. ?justifier=… ouvre la fenêtre « Justifier l'écart » :
/// motif de 20 à 500 caractères et case de confirmation, puis POST protégé (antiforgery) et redirection (PRG).
/// Ni le motif ni le texte recherché ne sont écrits dans le journal applicatif.
/// </summary>
public class RapprochementsModel(IRapprochementsApi api, TimeProvider horloge, ILogger<RapprochementsModel> journal) : PageModel
{
    public const string VueResultats = "_ResultatsRapprochements";

    /// <summary>Clé de ViewData : les chiffres clés sont rendus hors de la zone (réponse htmx).</summary>
    public const string HorsZone = "sb:hors-zone-rapprochements";

    [BindProperty(SupportsGet = true, Name = "source")]
    public string? CodeSource { get; set; }

    [BindProperty(SupportsGet = true, Name = "statut")]
    public string? CodeStatut { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    [BindProperty(SupportsGet = true, Name = "justifier")]
    public Guid? Justifier { get; set; }

    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VueRapprochements Vue { get; private set; } = null!;
    public FenetreJustificationVue? Fenetre { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    private Validateur Comptable => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync()
    {
        var fragment = Htmx.AttendUnFragment(Request);
        var releve = await ChargerAsync();
        if (!fragment && releve is not null) OuvrirFenetre(releve);

        Htmx.VarierSelonHtmx(Response);
        if (!fragment) return Page();
        var partielle = Partial(VueResultats, Vue);
        partielle.ViewData[HorsZone] = true;
        return partielle;
    }

    public async Task<IActionResult> OnPostJustifierAsync()
    {
        if (Justifier is not { } id) return BadRequest();
        var releve = await ChargerAsync();
        if (releve is null) return Page();
        var ligne = releve.Lignes.FirstOrDefault(l => l.Id == id);
        if (ligne is null || !ligne.AExpliquer)
        {
            TempData[Toast.Cle] = "Aucun changement : cette ligne n'a plus d'écart à expliquer.";
            return Redirect(Vue.Url);
        }

        var motif = string.IsNullOrWhiteSpace(Motif) ? null : Motif.Trim().ReplaceLineEndings("\n");
        if (motif is null || motif.Length < VueRapprochements.MotifMin || motif.Length > VueRapprochements.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueRapprochements.MotifMin} et {VueRapprochements.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        var vueLigne = VueRapprochements.Ligne(ligne, horloge.GetUtcNow(), null);
        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var issue = await api.JustifierAsync(Comptable, id, motif!, HttpContext.RequestAborted);
                journal.LogInformation("Ligne de rapprochement {LigneId} ({Source}) justifiée par {Login} ({Issue})", id, releve.Source, Comptable.Login, issue);
                TempData[Toast.Cle] = issue == IssueJustification.Faite
                    ? VueRapprochements.Toast(vueLigne)
                    : "Aucun changement : cette ligne n'a plus d'écart à expliquer.";
                return Redirect(Vue.Url);
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Justification impossible sur {LigneId} (statut {Statut}), incident {Reference}", id, e.CodeAffiche, reference);
                ErreurAction = $"La justification n'a pas été enregistrée : le service ne répond pas. Réessayez. Référence : {reference}.";
            }
        }

        Fenetre = new FenetreJustificationVue(vueLigne, VueRapprochements.Nature(ligne.Statut));
        return Page();
    }

    private void OuvrirFenetre(ReleveRapproche releve)
    {
        if (Justifier is { } id && releve.Lignes.FirstOrDefault(l => l.Id == id) is { AExpliquer: true } ligne)
            Fenetre = new FenetreJustificationVue(VueRapprochements.Ligne(ligne, horloge.GetUtcNow(), null), VueRapprochements.Nature(ligne.Statut));
    }

    private async Task<ReleveRapproche?> ChargerAsync()
    {
        var source = VueRapprochements.LireSource(CodeSource);
        var filtre = VueRapprochements.LireFiltre(CodeStatut);
        var texte = VueRapprochements.NettoyerRecherche(Q);
        try
        {
            var releve = await api.LireAsync(Comptable, source, HttpContext.RequestAborted);
            Vue = VueRapprochements.Depuis(releve, filtre, texte, horloge.GetUtcNow());
            return releve;
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Rapprochements indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueRapprochements.Erreur(e, reference, source, filtre, texte);
            return null;
        }
    }
}
