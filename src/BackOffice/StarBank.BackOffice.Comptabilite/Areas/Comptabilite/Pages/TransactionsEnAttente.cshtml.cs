using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Comptabilite.Transactions;

namespace StarBank.BackOffice.Comptabilite.Areas.Comptabilite.Pages;

/// <summary>
/// Transactions en attente (Action-sensible.dc.html). Valider ou rejeter passe par une fenêtre rendue par le serveur
/// (?transaction=…&amp;decision=valider|rejeter) : motif de 20 à 500 caractères, nouvelle saisie du mot de passe
/// et case de confirmation, puis POST protégé par le jeton antiforgery et redirection (PRG) avec une notification.
/// Au troisième mot de passe incorrect, la session est fermée (verrouillage du poste).
/// </summary>
public class TransactionsEnAttenteModel(
    ITransactionsEnAttenteApi api,
    IVerificationMotDePasseApi motsDePasse,
    IDeconnexionApi deconnexion,
    EssaisMotDePasse essais,
    ILogger<TransactionsEnAttenteModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "transaction")]
    public Guid? Transaction { get; set; }

    [BindProperty(SupportsGet = true, Name = "decision")]
    public string? Decision { get; set; }

    [BindProperty]
    public string? Motif { get; set; }

    [BindProperty]
    public string? MotDePasse { get; set; }

    [BindProperty]
    public bool Confirme { get; set; }

    public IReadOnlyList<LigneTransactionVue> Lignes { get; private set; } = [];
    public FenetreDecisionVue? Fenetre { get; private set; }

    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private Validateur Comptable => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync()
    {
        await ChargerAsync();
        OuvrirFenetre();
        return Page();
    }

    public async Task<IActionResult> OnPostDeciderAsync()
    {
        if (Transaction is not { } id || VueTransactionsEnAttente.LireDecision(Decision) is not { } decision)
            return BadRequest();

        await ChargerAsync();
        if (MessageErreur is not null) return Page();
        if (Lignes.FirstOrDefault(l => l.Id == id) is not { } ligne)
        {
            TempData[Toast.Cle] = "Aucun changement : la transaction a déjà été traitée.";
            return Redirect(VueTransactionsEnAttente.Url);
        }

        var motif = Nettoyer(Motif);
        if (motif is null || motif.Length < VueTransactionsEnAttente.MotifMin || motif.Length > VueTransactionsEnAttente.MotifMax)
            ModelState.AddModelError(nameof(Motif),
                $"Le motif doit faire entre {VueTransactionsEnAttente.MotifMin} et {VueTransactionsEnAttente.MotifMax} caractères.");
        if (string.IsNullOrEmpty(MotDePasse))
            ModelState.AddModelError(nameof(MotDePasse), "Saisissez votre mot de passe.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                if (!await motsDePasse.VerifierAsync(Comptable.Id, MotDePasse!, HttpContext.RequestAborted))
                {
                    var restants = essais.Echec(Comptable.Id);
                    journal.LogWarning("Mot de passe incorrect avant une décision sur {TransactionId} par {Login} ({Restants} essais restants)",
                        id, Comptable.Login, restants);
                    if (restants == 0)
                    {
                        essais.Reussite(Comptable.Id);
                        await DeconnexionEmploye.DeconnecterAsync(HttpContext, deconnexion, journal);
                        return LocalRedirect("/Connexion");
                    }
                    ModelState.AddModelError(nameof(MotDePasse), VueTransactionsEnAttente.EssaisRestants(restants));
                }
                else
                {
                    essais.Reussite(Comptable.Id);
                    var issue = await api.DeciderAsync(Comptable, id, decision, motif!, HttpContext.RequestAborted);
                    journal.LogInformation("Transaction {TransactionId} : {Decision} par {Login} ({Issue})", id, decision, Comptable.Login, issue);
                    switch (issue)
                    {
                        case IssueDecision.Faite:
                            TempData[Toast.Cle] = VueTransactionsEnAttente.Toast(ligne.Reference, decision);
                            return Redirect(VueTransactionsEnAttente.Url);
                        case IssueDecision.Introuvable:
                        case IssueDecision.DejaTraitee:
                            TempData[Toast.Cle] = "Aucun changement : la transaction a déjà été traitée.";
                            return Redirect(VueTransactionsEnAttente.Url);
                        case IssueDecision.QuatreYeux:
                            ErreurAction = "Vous avez saisi cette opération : un autre comptable doit la valider ou la rejeter.";
                            break;
                    }
                }
            }
            catch (ApiCoreException e) when (e.EstRefusMetier)
            {
                // Règle de gestion de l'API (solde insuffisant, compte bloqué…) : son message est écrit pour l'employé.
                journal.LogWarning("Décision refusée par l'API Core sur {TransactionId} par {Login} (statut {Statut})", id, Comptable.Login, e.CodeAffiche);
                ErreurAction = string.IsNullOrWhiteSpace(e.Probleme?.Detail)
                    ? "L'API Core a refusé la décision. L'opération reste en attente : vérifiez-la ou rejetez-la."
                    : $"{e.Probleme.Detail} L'opération reste en attente : vérifiez-la ou rejetez-la.";
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Décision impossible sur {TransactionId} (statut {Statut}), incident {Reference}", id, e.CodeAffiche, reference);
                ErreurAction = $"La décision n'a pas été enregistrée : le service ne répond pas. Réessayez. Référence : {reference}.";
            }
        }

        // Le mot de passe n'est jamais renvoyé ; le motif saisi est conservé.
        MotDePasse = null;
        Fenetre = VueTransactionsEnAttente.Fenetre(ligne, decision);
        return Page();
    }

    private void OuvrirFenetre()
    {
        if (Transaction is { } id && VueTransactionsEnAttente.LireDecision(Decision) is { } d
            && Lignes.FirstOrDefault(l => l.Id == id) is { } ligne)
            Fenetre = VueTransactionsEnAttente.Fenetre(ligne, d);
    }

    private async Task ChargerAsync()
    {
        try
        {
            var liste = await api.ListerAsync(Comptable, HttpContext.RequestAborted);
            Lignes = liste.Select(VueTransactionsEnAttente.Ligne).ToList();
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Transactions en attente indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = "Le service des transactions ne répond pas. Réessayez dans quelques instants.";
        }
    }

    private static string? Nettoyer(string? texte) =>
        string.IsNullOrWhiteSpace(texte) ? null : texte.Trim().ReplaceLineEndings("\n");
}
