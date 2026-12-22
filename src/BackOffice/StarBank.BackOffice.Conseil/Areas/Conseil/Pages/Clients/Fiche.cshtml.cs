using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Clients;

/// <summary>
/// Fiche client (Fiche-client.dc.html). Le filtre des opérations passe par htmx (zone des opérations seule) ;
/// sans JavaScript, le même lien recharge la page. Le gel et la réactivation de l'accès en ligne passent
/// par une fenêtre de confirmation rendue par le serveur (?decision=geler), avec un motif obligatoire,
/// puis un POST protégé par le jeton antiforgery et une redirection (PRG).
/// Un client hors du portefeuille du conseiller donne 404, comme un client inexistant.
/// </summary>
public class FicheModel(IClientsApi api, TimeProvider horloge, ILogger<FicheModel> journal) : PageModel
{
    public const string VueOperations = "_OperationsFiche";
    public const string CibleOperations = "operations-fiche";

    [BindProperty(SupportsGet = true, Name = "ops")]
    public string? Ops { get; set; }

    /// <summary>Fenêtre de confirmation ouverte : « geler » ou « reactiver ».</summary>
    [BindProperty(SupportsGet = true, Name = "decision")]
    public string? Decision { get; set; }

    /// <summary>« code » : fenêtre « Envoyer un nouveau code » ouverte.</summary>
    [BindProperty(SupportsGet = true, Name = "fenetre")]
    public string? FenetreDemandee { get; set; }

    [BindProperty]
    public string? Motif { get; set; }

    [BindProperty]
    public bool Confirme { get; set; }

    public VueFicheClient? Vue { get; private set; }

    /// <summary>Décision dont la fenêtre est ouverte (null : fenêtre fermée).</summary>
    public DecisionAcces? Fenetre { get; private set; }

    /// <summary>Fenêtre « Envoyer un nouveau code » ouverte.</summary>
    public bool FenetreCode { get; private set; }

    /// <summary>Fenêtre « Créer une demande d'accès » ouverte.</summary>
    public bool FenetreDemandeAcces { get; private set; }

    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private Acteur Conseiller => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        var filtre = VueFicheClient.LireFiltre(Ops);
        Htmx.VarierSelonHtmx(Response);

        var trouve = await ChargerAsync(id, filtre);
        if (!trouve) return NotFound();

        if (Vue is not null && Htmx.AttendUnFragment(Request) && Request.Headers["HX-Target"] == CibleOperations)
            return Partial(VueOperations, Vue);

        if (Vue is not null && VueFicheClient.LireDecision(Decision) is { } d && Autorisee(Vue, d))
            Fenetre = d;
        else if (Vue is { PeutGeler: true } && FenetreDemandee == VueFicheClient.FenetreCode)
            FenetreCode = true;
        else if (Vue is { PeutDemanderAcces: true } && FenetreDemandee == VueFicheClient.FenetreDemande)
            FenetreDemandeAcces = true;
        return Page();
    }

    /// <summary>Nouveau code d'accès en ligne, envoyé par e-mail après confirmation (PRG).</summary>
    public async Task<IActionResult> OnPostCodeAsync(Guid id)
    {
        var filtre = VueFicheClient.LireFiltre(Ops);
        ConfirmationManquante = !Confirme;
        if (!ConfirmationManquante)
        {
            try
            {
                var resultat = await api.EnvoyerNouveauCodeAsync(Conseiller, id, HttpContext.RequestAborted);
                if (resultat == ResultatAcces.Introuvable) return NotFound();
                journal.LogInformation("Accès en ligne : nouveau code pour le client {ClientId} par {Login} ({Resultat})", id, User.Login(), resultat);
                TempData[Toast.Cle] = resultat == ResultatAcces.SansEffet
                    ? "Aucun envoi : l'accès en ligne n'est plus actif."
                    : "Nouveau code envoyé par e-mail · enregistré dans le journal d'audit";
                return Redirect(VueFicheClient.Adresse(id, filtre));
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Envoi d'un nouveau code impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            }
        }

        if (!await ChargerAsync(id, filtre)) return NotFound();
        if (Vue is { PeutGeler: true }) FenetreCode = true;
        else if (Vue is not null) return Redirect(VueFicheClient.Adresse(id, filtre));
        return Page();
    }

    /// <summary>Demande d'accès en ligne créée en agence, au nom du client, après confirmation (PRG).</summary>
    public async Task<IActionResult> OnPostDemandeAsync(Guid id)
    {
        var filtre = VueFicheClient.LireFiltre(Ops);
        ConfirmationManquante = !Confirme;
        if (!ConfirmationManquante)
        {
            try
            {
                var issue = await api.CreerDemandeAccesAsync(Conseiller, id, HttpContext.RequestAborted);
                if (issue == IssueDemandeAcces.Introuvable) return NotFound();
                journal.LogInformation("Accès en ligne : demande en agence pour le client {ClientId} par {Login} ({Issue})", id, User.Login(), issue);
                TempData[Toast.Cle] = issue switch
                {
                    IssueDemandeAcces.AccesExistant => "Aucune demande créée : ce client a déjà un accès en ligne.",
                    IssueDemandeAcces.DemandeEnCours => "Aucune demande créée : une demande d'accès est déjà en cours pour ce client.",
                    _ => "Demande d'accès créée · à traiter dans « Accès en ligne »"
                };
                return Redirect(VueFicheClient.Adresse(id, filtre));
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Création d'une demande d'accès impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            }
        }

        if (!await ChargerAsync(id, filtre)) return NotFound();
        if (Vue is { PeutDemanderAcces: true }) FenetreDemandeAcces = true;
        else if (Vue is not null) return Redirect(VueFicheClient.Adresse(id, filtre));
        return Page();
    }

    public async Task<IActionResult> OnPostAccesAsync(Guid id)
    {
        var filtre = VueFicheClient.LireFiltre(Ops);
        if (VueFicheClient.LireDecision(Decision) is not { } decision)
            return BadRequest();

        var motif = VueFicheClient.NettoyerMotif(Motif);
        if (motif is null || motif.Length < VueFicheClient.MotifMin || motif.Length > VueFicheClient.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueFicheClient.MotifMin} et {VueFicheClient.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var resultat = await api.ChangerAccesEnLigneAsync(Conseiller, id, decision, motif!, HttpContext.RequestAborted);
                if (resultat == ResultatAcces.Introuvable) return NotFound();

                journal.LogInformation("Accès en ligne : {Decision} pour le client {ClientId} par {Login} ({Resultat})",
                    decision, id, User.Login(), resultat);
                TempData[Toast.Cle] = resultat == ResultatAcces.SansEffet
                    ? "Aucun changement : l'accès en ligne avait déjà été modifié."
                    : decision == DecisionAcces.Geler
                        ? "Accès en ligne gelé · motif enregistré dans le journal d'audit"
                        : "Accès en ligne réactivé · motif enregistré dans le journal d'audit";
                return Redirect(VueFicheClient.Adresse(id, filtre));
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Changement d'accès en ligne impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            }
        }

        // Fenêtre rouverte avec les erreurs (le motif saisi est conservé).
        if (!await ChargerAsync(id, filtre)) return NotFound();
        if (Vue is not null && Autorisee(Vue, decision)) Fenetre = decision;
        else if (Vue is not null) return Redirect(VueFicheClient.Adresse(id, filtre));
        return Page();
    }

    private static bool Autorisee(VueFicheClient vue, DecisionAcces d) =>
        d == DecisionAcces.Geler ? vue.PeutGeler : vue.PeutReactiver;

    /// <returns>false si le client est introuvable ; en cas de panne, true avec <see cref="MessageErreur"/>.</returns>
    private async Task<bool> ChargerAsync(Guid id, FiltreOperations filtre)
    {
        try
        {
            var fiche = await api.LireFicheAsync(Conseiller, id, HttpContext.RequestAborted);
            if (fiche is null) return false;
            Vue = VueFicheClient.Depuis(fiche, filtre, horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Fiche client indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = VueFicheClient.MessageErreur(e);
        }
        return true;
    }
}
