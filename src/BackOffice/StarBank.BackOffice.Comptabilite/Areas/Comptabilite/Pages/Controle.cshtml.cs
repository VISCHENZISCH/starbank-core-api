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
/// Contrôle interne : soldes recalculés à l'ouverture de la page, écarts de caisse et caisses oubliées. ?expliquer=… ouvre la
/// fenêtre d'explication (motif et confirmation), puis POST protégé et redirection. Un solde faux n'a pas de bouton :
/// il se corrige, il ne s'explique pas. Le motif n'est jamais écrit dans le journal applicatif.
/// </summary>
public class ControleModel(IControleApi api, TimeProvider horloge, ILogger<ControleModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "expliquer")]
    public Guid? Expliquer { get; set; }

    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VueControle Vue { get; private set; } = null!;
    public CaisseControleeVue? Fenetre { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostExpliquerAsync()
    {
        if (Expliquer is not { } id) return BadRequest();
        var motif = string.IsNullOrWhiteSpace(Motif) ? null : Motif.Trim().ReplaceLineEndings("\n");
        if (motif is null || motif.Length < VueRapprochements.MotifMin || motif.Length > VueRapprochements.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueRapprochements.MotifMin} et {VueRapprochements.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var refus = await api.ExpliquerAsync(new Validateur(User.EmployeId(), User.Login()), id, motif!, HttpContext.RequestAborted);
                if (refus is null)
                {
                    journal.LogInformation("Écart de la caisse {CaisseId} expliqué par {Login}", id, User.Login());
                    TempData[Toast.Cle] = "Écart expliqué · motif enregistré dans le journal d'audit";
                    return Redirect(VueControle.UrlBase);
                }
                ErreurAction = refus;
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Explication impossible pour la caisse {CaisseId} (statut {Statut}), incident {Reference}", id, e.CodeAffiche, reference);
                ErreurAction = $"L'explication n'a pas été enregistrée. Réessayez. Référence : {reference}.";
            }
        }

        await ChargerAsync();
        if (Fenetre is not null || Vue.EnErreur) return Page();
        TempData[Toast.Cle] = ErreurAction ?? "Aucun changement : cette caisse n'a plus d'écart à expliquer.";
        return Redirect(VueControle.UrlBase);
    }

    private async Task ChargerAsync()
    {
        try
        {
            Vue = VueControle.Depuis(await api.LireAsync(HttpContext.RequestAborted), horloge.GetUtcNow());
            Fenetre = Vue.Caisses.FirstOrDefault(c => c.Id == Expliquer && c.HrefExpliquer is not null);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Contrôle interne indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueControle.Erreur(e, reference);
        }
    }
}
