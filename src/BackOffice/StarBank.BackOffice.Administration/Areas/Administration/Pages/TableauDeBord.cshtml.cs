using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>
/// Tableau de bord de l'administrateur : statistiques, sessions ouvertes, échecs de connexion récents.
/// Fermer une session passe par une fenêtre de confirmation rendue par le serveur (?fermer=id), puis un POST protégé
/// contre la falsification de requête et une redirection ; la session courante ne se ferme pas d'ici.
/// Révoquer toutes les sessions d'un employé suit le même chemin (?revoquer=employeId, puis POST ?handler=Revoquer) ;
/// l'administrateur ne révoque pas les siennes d'ici (il serait déconnecté).
/// </summary>
public class TableauDeBordModel(IAdministrationApi api, IOptions<ConfigurationPostes> postes, TimeProvider horloge, ILogger<TableauDeBordModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "fermer")] public Guid? Fermer { get; set; }

    /// <summary>Employé dont toutes les sessions sont à révoquer.</summary>
    [BindProperty(SupportsGet = true, Name = "revoquer")] public Guid? Revoquer { get; set; }

    public VueTableauDeBordAdmin Vue { get; private set; } = null!;

    /// <summary>Session dont la fenêtre de confirmation est ouverte.</summary>
    public SessionVue? SessionAFermer { get; private set; }

    /// <summary>Une session de l'employé dont la fenêtre de révocation est ouverte (login, rôle, nombre de sessions).</summary>
    public SessionVue? EmployeARevoquer { get; private set; }
    public string? ErreurAction { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        await ChargerAsync();
        SessionAFermer = Trouver();
        EmployeARevoquer = TrouverEmploye();
        return Page();
    }

    public async Task<IActionResult> OnPostRevoquerAsync()
    {
        if (Revoquer is not { } employeId) return BadRequest();
        if (employeId == User.EmployeId())
        {
            ErreurAction = "Ce sont vos propres sessions : déconnectez-vous pour fermer la vôtre.";
        }
        else
        {
            try
            {
                var issue = await api.RevoquerSessionsAsync(employeId, HttpContext.RequestAborted);
                journal.LogInformation("Sessions de l'employé {EmployeId} : révocation demandée par {Login} ({Issue})", employeId, User.Login(), issue);
                TempData[Toast.Cle] = issue == IssueRevocationSessions.Faite
                    ? "Sessions révoquées · l'employé devra se reconnecter sur tous ses postes, l'action est enregistrée dans le journal d'audit"
                    : "Cet employé n'existe plus : la liste est à jour.";
                return Redirect(LiensAdministration.TableauDeBord);
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Révocation des sessions impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueTableauDeBordAdmin.MessageErreurApi(e)} Référence : {reference}.";
            }
        }

        await ChargerAsync();
        EmployeARevoquer = TrouverEmploye();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (Fermer is not { } id) return BadRequest();
        try
        {
            var issue = await api.FermerSessionAsync(id, HttpContext.RequestAborted);
            journal.LogInformation("Session {SessionId} : fermeture demandée par {Login} ({Issue})", id, User.Login(), issue);
            switch (issue)
            {
                case IssueFermetureSession.Fermee:
                    TempData[Toast.Cle] = "Session fermée · l'employé devra se reconnecter, l'action est enregistrée dans le journal d'audit";
                    return Redirect(LiensAdministration.TableauDeBord);
                case IssueFermetureSession.SessionCourante:
                    ErreurAction = "C'est votre propre session : déconnectez-vous pour la fermer.";
                    break;
                default:
                    TempData[Toast.Cle] = "Cette session n'existe plus ou était déjà fermée : la liste est à jour.";
                    return Redirect(LiensAdministration.TableauDeBord);
            }
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Fermeture de session impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = $"{VueTableauDeBordAdmin.MessageErreurApi(e)} Référence : {reference}.";
        }

        await ChargerAsync();
        SessionAFermer = Trouver();
        return Page();
    }

    private SessionVue? TrouverEmploye() =>
        Revoquer is { } id && !Vue.EnErreur ? Vue.Sessions.FirstOrDefault(s => s.EmployeId == id && !s.Soi) : null;

    private SessionVue? Trouver() => Fermer is { } id && !Vue.EnErreur ? Vue.Sessions.FirstOrDefault(s => s.Id == id && !s.Courante) : null;

    /// <summary>Actions sensibles des sept derniers jours, pour la carte de chaleur. Un échec ici ne prive pas l'administrateur du reste de la page.</summary>
    private async Task<PageAudit?> LireSensiblesAsync(CancellationToken ct)
    {
        try
        {
            return await api.RechercherAuditAsync(new(PeriodeAudit.SeptJours, FiltreAudit.Sensibles, null, 1, IAdministrationApi.TailleMaxPageAudit), ct);
        }
        catch (ApiCoreException e)
        {
            journal.LogWarning(e, "Carte des actions sensibles indisponible (statut {Statut})", e.CodeAffiche);
            return null;
        }
    }

    private async Task ChargerAsync()
    {
        var maintenant = horloge.GetUtcNow();
        try
        {
            var ct = HttpContext.RequestAborted;
            var stats = await api.LireStatistiquesAsync(ct);
            var sessions = await api.ListerSessionsAsync(ct);
            var echecs = await api.ListerEchecsConnexionAsync(maintenant.AddHours(-24), ct);
            Vue = VueTableauDeBordAdmin.Depuis(stats, sessions, echecs, postes.Value, maintenant, User.EmployeId(), await LireSensiblesAsync(ct));
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Tableau de bord d'administration indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueTableauDeBordAdmin.Erreur(e, reference);
        }
    }
}
