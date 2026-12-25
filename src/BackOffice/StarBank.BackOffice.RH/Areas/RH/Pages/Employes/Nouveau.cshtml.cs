using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;
using StarBank.BackOffice.RH.Employes;

namespace StarBank.BackOffice.RH.Areas.RH.Pages.Employes;

/// <summary>
/// Nouvel employé en trois étapes rendues par le serveur : identité et rôle, vérification (fenêtre),
/// création idempotente (clé) puis fenêtre « Compte créé ». L'employé reçoit un lien par e-mail, ou un mot de passe
/// provisoire montré une seule fois.
/// Le mot de passe est tiré à la confirmation, transmis par TempData chiffré, jamais journalisé.
/// </summary>
public class NouveauModel(IEmployesApi api, ILogger<NouveauModel> journal) : PageModel
{
    public const string CleSucces = "sb:nouvel-employe";

    [BindProperty] public string? Nom { get; set; }
    [BindProperty] public string? Matricule { get; set; }
    [BindProperty] public string? Login { get; set; }
    [BindProperty] public string? Role { get; set; }
    [BindProperty] public string? Email { get; set; }

    /// <summary>Lien par e-mail ou mot de passe provisoire (<see cref="ModesMotDePasse"/>).</summary>
    [BindProperty] public string? Mode { get; set; }
    [BindProperty] public Guid? Cle { get; set; }

    public EtapeNouvelEmploye Etape { get; private set; } = EtapeNouvelEmploye.Saisie;
    public VueNouvelEmploye Vue { get; private set; } = null!;
    public DemandeEmploye? Demande { get; private set; }
    public (Guid Id, string Nom, string Login, string MotDePasse, string Email)? Succes { get; private set; }
    public string? ErreurAction { get; private set; }

    private bool Admin => User.IsInRole(RolesApi.Administrateur);
    private SaisieEmploye Saisie => new(Nom, Matricule, Login, Role, Email, Mode);
    private AuteurRH Auteur => new(User.EmployeId(), User.Login(), Admin);

    public IActionResult OnGet()
    {
        if (TempData[CleSucces] is string s && s.Split('|', 5) is [var id, var nom, var login, var mdp, var email] && Guid.TryParse(id, out var employeId))
        {
            Succes = (employeId, nom, login, mdp, email);
            Etape = EtapeNouvelEmploye.Confirmation;
            // La page qui montre le mot de passe provisoire ne doit être gardée par aucun cache (ni retour arrière).
            Response.Headers.CacheControl = "no-store";
        }
        Vue = VueNouvelEmploye.Depuis(Saisie, Admin);
        return Page();
    }

    public IActionResult OnPostVerifier()
    {
        Vue = VueNouvelEmploye.Depuis(Saisie, Admin);
        var v = VueNouvelEmploye.Valider(Saisie, Admin, Guid.NewGuid(), "x");
        if (Rapporter(v)) return Page();
        Demande = v.Demande;
        Etape = EtapeNouvelEmploye.Verification;
        return Page();
    }

    public IActionResult OnPostModifier()
    {
        Vue = VueNouvelEmploye.Depuis(Saisie, Admin);
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmerAsync()
    {
        if (Cle is not { } cle || cle == Guid.Empty) return BadRequest();
        Vue = VueNouvelEmploye.Depuis(Saisie, Admin);
        var v = VueNouvelEmploye.Valider(Saisie, Admin, cle, VueNouvelEmploye.MotDePasseProvisoire());
        if (Rapporter(v)) return Page();
        var demande = v.Demande!;
        try
        {
            var r = await api.CreerAsync(Auteur, demande, HttpContext.RequestAborted);
            switch (r.Issue)
            {
                case IssueCreationEmploye.Cree when r.Id is { } id:
                    journal.LogInformation("Compte employé {EmployeId} ({Role}) créé par {Login}, clé {Cle}", id, demande.Role, User.Login(), cle);
                    TempData[CleSucces] = string.Join('|', id, demande.Nom.Replace('|', ' '), demande.Login, demande.MotDePasseProvisoire, demande.Email);
                    return Redirect(LiensRH.NouvelEmploye);
                case IssueCreationEmploye.DejaCree when r.Id is { } deja:
                    // Double envoi : le compte existe déjà, le mot de passe n'est plus affichable.
                    TempData[Commun.Composants.Toast.Cle] = "Ce compte vient d'être créé : ouvrez sa fiche.";
                    return Redirect(LiensRH.FicheEmploye(deja));
                case IssueCreationEmploye.Doublon:
                    var champ = r.Champ == nameof(DemandeEmploye.Login) ? nameof(SaisieEmploye.Login) : nameof(SaisieEmploye.Matricule);
                    ModelState.AddModelError(champ, champ == nameof(SaisieEmploye.Login) ? "Cet identifiant est déjà utilisé." : "Ce matricule est déjà utilisé.");
                    return Page();
                default:
                    ErreurAction = r.Refus ?? "L'API Core a refusé la création du compte.";
                    return Page();
            }
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Création de compte employé impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = $"{VueEmployes.MessageErreurApi(e)} Référence : {reference}.";
            return Page();
        }
    }

    private bool Rapporter(ValidationEmploye v)
    {
        foreach (var (champ, message) in v.Erreurs) ModelState.AddModelError(champ, message);
        return v.Erreurs.Count > 0;
    }
}
