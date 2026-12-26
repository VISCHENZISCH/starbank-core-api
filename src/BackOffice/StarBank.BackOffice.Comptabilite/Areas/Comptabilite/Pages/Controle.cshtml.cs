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
/// fenêtre d'explication (motif et confirmation), ?cloturer=… celle de la clôture pour un guichetier absent, puis POST protégé et redirection. Un solde faux n'a pas de bouton :
/// il se corrige, il ne s'explique pas. Le motif n'est jamais écrit dans le journal applicatif.
/// </summary>
public class ControleModel(IControleApi api, TimeProvider horloge, ILogger<ControleModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "expliquer")]
    public Guid? Expliquer { get; set; }

    [BindProperty(SupportsGet = true, Name = "cloturer")]
    public Guid? Cloturer { get; set; }

    [BindProperty] public string? Especes { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VueControle Vue { get; private set; } = null!;
    public CaisseControleeVue? Fenetre { get; private set; }
    public CaisseControleeVue? FenetreCloture { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostExpliquerAsync()
    {
        if (Expliquer is not { } id) return BadRequest();
        return await EnregistrerAsync(id, "Explication de l'écart", "Écart expliqué · motif enregistré dans le journal d'audit",
            "Aucun changement : cette caisse n'a plus d'écart à expliquer.",
            (comptable, motif) => api.ExpliquerAsync(comptable, id, motif, HttpContext.RequestAborted));
    }

    public async Task<IActionResult> OnPostCloturerAsync()
    {
        if (Cloturer is not { } id) return BadRequest();
        var comptees = Format.LireFrancs(Especes);
        if (comptees is null) ModelState.AddModelError(nameof(Especes), "Saisissez les espèces comptées en francs, sans décimales (0 si le tiroir est vide).");
        return await EnregistrerAsync(id, "Clôture pour un guichetier absent", "Caisse clôturée · motif enregistré dans le journal d'audit",
            "Aucun changement : cette caisse est déjà clôturée.",
            (comptable, motif) => api.CloturerAsync(comptable, id, comptees!.Value, motif, HttpContext.RequestAborted));
    }

    /// <summary>Contrôles communs (motif, confirmation), appel de l'API, puis redirection ; la fenêtre reste ouverte tant qu'il y a une erreur.</summary>
    private async Task<IActionResult> EnregistrerAsync(
        Guid id, string action, string succes, string sansEffet, Func<Validateur, string, Task<string?>> envoyer)
    {
        var motif = string.IsNullOrWhiteSpace(Motif) ? null : Motif.Trim().ReplaceLineEndings("\n");
        if (motif is null || motif.Length < VueRapprochements.MotifMin || motif.Length > VueRapprochements.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueRapprochements.MotifMin} et {VueRapprochements.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var refus = await envoyer(new Validateur(User.EmployeId(), User.Login()), motif!);
                if (refus is null)
                {
                    journal.LogInformation("{Action} : caisse {CaisseId}, par {Login}", action, id, User.Login());
                    TempData[Toast.Cle] = succes;
                    return Redirect(VueControle.UrlBase);
                }
                ErreurAction = refus;
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "{Action} impossible pour la caisse {CaisseId} (statut {Statut}), incident {Reference}", action, id, e.CodeAffiche, reference);
                ErreurAction = $"Rien n'a été enregistré. Réessayez. Référence : {reference}.";
            }
        }

        await ChargerAsync();
        if (Fenetre is not null || FenetreCloture is not null || Vue.EnErreur) return Page();
        TempData[Toast.Cle] = ErreurAction ?? sansEffet;
        return Redirect(VueControle.UrlBase);
    }

    private async Task ChargerAsync()
    {
        try
        {
            Vue = VueControle.Depuis(await api.LireAsync(HttpContext.RequestAborted), horloge.GetUtcNow(), User.Login());
            Fenetre = Vue.Caisses.FirstOrDefault(c => c.Id == Expliquer && c.HrefExpliquer is not null);
            FenetreCloture = Vue.Caisses.FirstOrDefault(c => c.Id == Cloturer && c.HrefCloturer is not null);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Contrôle interne indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueControle.Erreur(e, reference);
        }
    }
}
