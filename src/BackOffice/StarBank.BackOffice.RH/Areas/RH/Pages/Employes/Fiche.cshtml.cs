using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;
using StarBank.BackOffice.RH.Employes;

namespace StarBank.BackOffice.RH.Areas.RH.Pages.Employes;

/// <summary>
/// Fiche employé : informations du compte, journal, désactivation, réactivation, changement de rôle ou d'e-mail
/// et réinitialisations (mot de passe, second facteur). L'action passe par une fenêtre rendue par le serveur (?decision=desactiver), avec motif obligatoire
/// et case de confirmation, puis POST protégé et redirection (PRG). Le motif n'est jamais écrit dans le journal applicatif.
/// Le mot de passe provisoire d'une réinitialisation est tiré ici, montré une seule fois (TempData, page no-store) :
/// s'il est perdu, on en tire un nouveau.
/// </summary>
public class FicheModel(IEmployesApi api, IOptions<ConfigurationPostes> postes, TimeProvider horloge, ILogger<FicheModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "decision")] public string? Decision { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    /// <summary>Code du rôle choisi (changement de rôle seulement).</summary>
    [BindProperty] public string? Role { get; set; }

    /// <summary>Nouvelle adresse (modification de l'e-mail seulement) ; vide pour la retirer.</summary>
    [BindProperty] public string? Email { get; set; }

    /// <summary>Lien ou mot de passe provisoire (réinitialisation du mot de passe seulement).</summary>
    [BindProperty] public string? Mode { get; set; }

    public const string CleMotDePasse = "sb:mot-de-passe-reinitialise";

    public VueFicheEmploye? Vue { get; private set; }
    public ActionCompte? Fenetre { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }
    public string? MotDePasseProvisoire { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private AuteurRH Auteur => new(User.EmployeId(), User.Login(), User.IsInRole(RolesApi.Administrateur));

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        if (TempData[CleMotDePasse] is string motDePasse)
        {
            MotDePasseProvisoire = motDePasse;
            // La page qui montre le mot de passe provisoire ne doit être gardée par aucun cache (ni retour arrière).
            Response.Headers.CacheControl = "no-store";
        }
        if (Vue is not null && VueFicheEmploye.LireAction(Decision) is { } a && Vue.Autorise(a)) Fenetre = a;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id)
    {
        if (VueFicheEmploye.LireAction(Decision) is not { } action) return BadRequest();
        var motif = string.IsNullOrWhiteSpace(Motif) ? null : Motif.Trim();
        if (motif is null || motif.Length < VueFicheEmploye.MotifMin || motif.Length > VueFicheEmploye.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueFicheEmploye.MotifMin} et {VueFicheEmploye.MotifMax} caractères.");
        var role = action == ActionCompte.ChangerRole ? VueNouvelEmploye.LireRole(Role, Auteur.Administrateur) : null;
        if (action == ActionCompte.ChangerRole && role is null)
            ModelState.AddModelError(nameof(Role), "Choisissez le nouveau rôle.");
        var mode = action == ActionCompte.ReinitialiserMotDePasse ? ModesMotDePasse.Lire(Mode) : null;
        if (action == ActionCompte.ReinitialiserMotDePasse && mode is null)
            ModelState.AddModelError(nameof(Mode), "Choisissez comment l'employé reçoit son mot de passe.");
        var email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim().ToLowerInvariant();
        if (action == ActionCompte.ModifierCourriel && email is not null && !AdresseCourriel.Valide(email))
            ModelState.AddModelError(nameof(Email), AdresseCourriel.Erreur);
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var motDePasse = mode == ModeMotDePasse.Provisoire ? VueNouvelEmploye.MotDePasseProvisoire() : null;
                var r = await Executer(action, id, motif!, motDePasse, role, email);
                switch (r.Issue)
                {
                    case IssueChangementEmploye.Introuvable:
                        return NotFound();
                    case IssueChangementEmploye.Refuse:
                        ErreurAction = r.Refus ?? "L'API Core a refusé la demande.";
                        break;
                    default:
                        journal.LogInformation("Compte employé {EmployeId} : {Action} par {Login} ({Issue})", id, action, User.Login(), r.Issue);
                        if (motDePasse is not null && r.Issue == IssueChangementEmploye.Fait) TempData[CleMotDePasse] = motDePasse;
                        TempData[Toast.Cle] = mode == ModeMotDePasse.Lien ? VueFicheEmploye.ToastLien : VueFicheEmploye.Toast(action, r.Issue);
                        return Redirect(LiensRH.FicheEmploye(id));
                }
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Action sur un compte employé impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueEmployes.MessageErreurApi(e)} Référence : {reference}.";
            }
        }

        if (!await ChargerAsync(id)) return NotFound();
        if (Vue is not null && (Vue.Autorise(action) || ErreurAction is not null)) Fenetre = action;
        else if (Vue is not null) return Redirect(LiensRH.FicheEmploye(id));
        return Page();
    }

    private Task<ResultatChangementEmploye> Executer(ActionCompte action, Guid id, string motif, string? motDePasse, string? role, string? email)
    {
        var ct = HttpContext.RequestAborted;
        return action switch
        {
            ActionCompte.Desactiver => api.ChangerEtatAsync(Auteur, id, DecisionEmploye.Desactiver, motif, ct),
            ActionCompte.Reactiver => api.ChangerEtatAsync(Auteur, id, DecisionEmploye.Reactiver, motif, ct),
            ActionCompte.ChangerRole => api.ChangerRoleAsync(Auteur, id, role!, motif, ct),
            ActionCompte.ModifierCourriel => api.ModifierCourrielAsync(Auteur, id, email, motif, ct),
            ActionCompte.ReinitialiserMotDePasse when motDePasse is null => api.EnvoyerLienAsync(Auteur, id, motif, ct),
            ActionCompte.ReinitialiserMotDePasse => api.ReinitialiserMotDePasseAsync(Auteur, id, motDePasse, motif, ct),
            _ => api.ReinitialiserSecondFacteurAsync(Auteur, id, motif, ct)
        };
    }

    private async Task<bool> ChargerAsync(Guid id)
    {
        try
        {
            var fiche = await api.LireAsync(id, HttpContext.RequestAborted);
            if (fiche is null) return false;
            Vue = VueFicheEmploye.Depuis(fiche, Auteur, horloge.GetUtcNow(), postes.Value);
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
