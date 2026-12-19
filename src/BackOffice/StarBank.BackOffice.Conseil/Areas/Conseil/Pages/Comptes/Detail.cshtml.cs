using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Conseil.Comptes;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Comptes;

/// <summary>
/// Détail d'un compte du portefeuille. Un compte hors portefeuille donne 404, comme un compte inexistant.
/// Le blocage et le déblocage passent par une fenêtre de confirmation rendue par le serveur (?decision=bloquer), avec un motif
/// obligatoire (20 à 500 caractères) inscrit au journal d'audit, puis un POST protégé par le jeton antiforgery et une redirection (PRG).
/// </summary>
public class DetailModel(IClientsApi api, TimeProvider horloge, ILogger<DetailModel> journal) : PageModel
{
    public const int NumeroMax = 20;

    /// <summary>Fenêtre de confirmation ouverte : « bloquer » ou « debloquer ».</summary>
    [BindProperty(SupportsGet = true, Name = "decision")]
    public string? Decision { get; set; }

    [BindProperty]
    public string? Motif { get; set; }

    [BindProperty]
    public bool Confirme { get; set; }

    public VueCompte? Vue { get; private set; }

    /// <summary>Décision dont la fenêtre est ouverte (null : fenêtre fermée).</summary>
    public DecisionCompte? Fenetre { get; private set; }

    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private Acteur Conseiller => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync(string numero)
    {
        if (string.IsNullOrWhiteSpace(numero) || numero.Length > NumeroMax) return NotFound();
        if (!await ChargerAsync(numero)) return NotFound();
        if (Vue is not null && VueCompte.LireDecision(Decision) is { } d && Vue.Autorise(d)) Fenetre = d;
        return Page();
    }

    public async Task<IActionResult> OnPostBlocageAsync(string numero)
    {
        if (string.IsNullOrWhiteSpace(numero) || numero.Length > NumeroMax) return NotFound();
        if (VueCompte.LireDecision(Decision) is not { } decision) return BadRequest();

        var motif = VueFicheClient.NettoyerMotif(Motif);
        if (motif is null || motif.Length < VueCompte.MotifMin || motif.Length > VueCompte.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueCompte.MotifMin} et {VueCompte.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                // L'identifiant du compte vient de l'API (jamais du formulaire) : il vérifie aussi la portée du portefeuille.
                var detail = await api.LireCompteAsync(Conseiller, numero.Trim(), HttpContext.RequestAborted);
                if (detail is null) return NotFound();

                var resultat = await api.ChangerBlocageCompteAsync(Conseiller, detail.Compte.Id, decision, motif!, HttpContext.RequestAborted);
                if (resultat == ResultatAcces.Introuvable) return NotFound();

                journal.LogInformation("Compte {Numero} : {Decision} par {Login} ({Resultat})", detail.Compte.Numero, decision, User.Login(), resultat);
                TempData[Toast.Cle] = resultat == ResultatAcces.SansEffet
                    ? decision == DecisionCompte.Bloquer
                        ? "Aucun changement : le compte était déjà bloqué."
                        : "Aucun changement : le compte n'était pas bloqué."
                    : decision == DecisionCompte.Bloquer
                        ? "Compte bloqué · motif enregistré dans le journal d'audit"
                        : "Compte débloqué · motif enregistré dans le journal d'audit";
                return Redirect(VueCompte.Adresse(detail.Compte.Numero));
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Blocage ou déblocage du compte impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            }
        }

        // Fenêtre rouverte avec les erreurs (le motif saisi est conservé).
        if (!await ChargerAsync(numero)) return NotFound();
        if (Vue is not null && Vue.Autorise(decision)) Fenetre = decision;
        else if (Vue is not null) return Redirect(Vue.Url);
        return Page();
    }

    /// <returns>false si le compte est introuvable ; en cas de panne, true avec <see cref="MessageErreur"/>.</returns>
    private async Task<bool> ChargerAsync(string numero)
    {
        try
        {
            var detail = await api.LireCompteAsync(Conseiller, numero.Trim(), HttpContext.RequestAborted);
            if (detail is null) return false;
            Vue = VueCompte.Depuis(detail, horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Compte indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = VueFicheClient.MessageErreur(e);
        }
        return true;
    }
}
