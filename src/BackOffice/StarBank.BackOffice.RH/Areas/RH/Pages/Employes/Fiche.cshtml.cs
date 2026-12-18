using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;
using StarBank.BackOffice.RH.Employes;

namespace StarBank.BackOffice.RH.Areas.RH.Pages.Employes;

/// <summary>
/// Fiche employé : informations du compte, journal, désactivation et réactivation.
/// La décision passe par une fenêtre rendue par le serveur (?decision=desactiver), avec motif obligatoire
/// et case de confirmation, puis POST protégé et redirection (PRG). Le motif n'est jamais écrit dans le journal applicatif.
/// </summary>
public class FicheModel(IEmployesApi api, TimeProvider horloge, ILogger<FicheModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "decision")] public string? Decision { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VueFicheEmploye? Vue { get; private set; }
    public DecisionEmploye? Fenetre { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private AuteurRH Auteur => new(User.EmployeId(), User.Login(), User.IsInRole(RolesApi.Administrateur));

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        if (Vue is not null && VueFicheEmploye.LireDecision(Decision) is { } d && Autorisee(Vue, d)) Fenetre = d;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id)
    {
        if (VueFicheEmploye.LireDecision(Decision) is not { } decision) return BadRequest();
        var motif = string.IsNullOrWhiteSpace(Motif) ? null : Motif.Trim();
        if (motif is null || motif.Length < VueFicheEmploye.MotifMin || motif.Length > VueFicheEmploye.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueFicheEmploye.MotifMin} et {VueFicheEmploye.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var r = await api.ChangerEtatAsync(Auteur, id, decision, motif!, HttpContext.RequestAborted);
                switch (r.Issue)
                {
                    case IssueChangementEmploye.Introuvable:
                        return NotFound();
                    case IssueChangementEmploye.Refuse:
                        ErreurAction = r.Refus ?? "L'API Core a refusé la demande.";
                        break;
                    default:
                        journal.LogInformation("Compte employé {EmployeId} : {Decision} par {Login} ({Issue})", id, decision, User.Login(), r.Issue);
                        TempData[Toast.Cle] = VueFicheEmploye.Toast(decision, r.Issue);
                        return Redirect(LiensRH.FicheEmploye(id));
                }
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Changement d'état d'un compte employé impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueEmployes.MessageErreurApi(e)} Référence : {reference}.";
            }
        }

        if (!await ChargerAsync(id)) return NotFound();
        if (Vue is not null && (Autorisee(Vue, decision) || ErreurAction is not null)) Fenetre = decision;
        else if (Vue is not null) return Redirect(LiensRH.FicheEmploye(id));
        return Page();
    }

    private static bool Autorisee(VueFicheEmploye v, DecisionEmploye d) => d == DecisionEmploye.Desactiver ? v.PeutDesactiver : v.PeutReactiver;

    private async Task<bool> ChargerAsync(Guid id)
    {
        try
        {
            var fiche = await api.LireAsync(id, HttpContext.RequestAborted);
            if (fiche is null) return false;
            Vue = VueFicheEmploye.Depuis(fiche, Auteur, horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Fiche employé indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = VueEmployes.MessageErreurApi(e);
        }
        return true;
    }
}
