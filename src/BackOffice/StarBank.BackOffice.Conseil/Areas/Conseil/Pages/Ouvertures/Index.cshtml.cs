using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Conseil.Ouvertures;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Ouvertures;

/// <summary>
/// Demandes d'ouverture faites sur le site. « Créer le client » ouvre le formulaire Nouveau client déjà rempli ; « Refuser » passe
/// par une fenêtre (?refuser=…) avec motif et confirmation, puis POST protégé et redirection (PRG).
/// </summary>
public class IndexModel(IOuverturesApi api, TimeProvider horloge, ILogger<IndexModel> journal) : PageModel
{
    public const string MessageDejaTraitee = "Aucun changement : cette demande a déjà été traitée.";

    [BindProperty(SupportsGet = true, Name = "refuser")] public Guid? DemandeId { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VueOuvertures Vue { get; private set; } = null!;

    /// <summary>Demande à refuser, montrée dans la fenêtre.</summary>
    public LigneOuvertureVue? ARefuser => DemandeId is { } id ? Vue.Demandes.FirstOrDefault(d => d.Id == id) : null;
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    public Task OnGetAsync() => ChargerAsync();

    public async Task<IActionResult> OnPostRefuserAsync()
    {
        if (DemandeId is not { } id) return BadRequest();
        var motif = VueFicheClient.NettoyerMotif(Motif);
        if (motif is null || motif.Length < VueFicheClient.MotifMin || motif.Length > VueFicheClient.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueFicheClient.MotifMin} et {VueFicheClient.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var resultat = await api.RefuserAsync(id, motif!, HttpContext.RequestAborted);
                journal.LogInformation("Demande d'ouverture {Demande} refusée par {Login} ({Resultat})", id, User.Login(), resultat);
                TempData[Toast.Cle] = resultat == ResultatAcces.Fait
                    ? "Demande refusée · le demandeur est prévenu par e-mail, motif enregistré dans le journal d'audit"
                    : MessageDejaTraitee;
                return Redirect(LiensConseil.Ouvertures);
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Refus d'une demande d'ouverture impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            }
        }

        await ChargerAsync();
        if (ARefuser is null && !Vue.EnErreur) return Redirect(LiensConseil.Ouvertures);
        return Page();
    }

    private async Task ChargerAsync()
    {
        try
        {
            Vue = VueOuvertures.Depuis(await api.ListerAsync(HttpContext.RequestAborted), horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Demandes d'ouverture indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueOuvertures.Erreur(e, reference);
        }
    }
}
