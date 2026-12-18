using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.Acces;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.AccesEnLigne;

/// <summary>
/// Accès en ligne du portefeuille : demandes en attente (activer ou refuser), accès actifs et gelés (geler, réactiver).
/// Chaque décision passe par une fenêtre rendue par le serveur (?demande=…&amp;decision=activer ou ?client=…&amp;decision=geler),
/// avec motif obligatoire et case de confirmation, puis POST protégé et redirection (PRG).
/// La liste (onglets, recherche, pages) passe par htmx ; sans JavaScript, les mêmes liens rechargent la page.
/// </summary>
public class IndexModel(IClientsApi api, TimeProvider horloge, ILogger<IndexModel> journal) : PageModel
{
    public const string VueResultats = "_ResultatsAcces";
    public const string Cible = "resultats-acces";

    [BindProperty(SupportsGet = true, Name = "etat")] public string? Etat { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? NumeroPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "demande")] public Guid? DemandeId { get; set; }
    [BindProperty(SupportsGet = true, Name = "client")] public Guid? ClientId { get; set; }
    [BindProperty(SupportsGet = true, Name = "decision")] public string? Decision { get; set; }

    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VueAccesEnLigne Vue { get; private set; } = null!;
    public FenetreAccesVue? Fenetre { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    private Acteur Conseiller => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync()
    {
        await ChargerAsync();
        Htmx.VarierSelonHtmx(Response);
        if (Htmx.AttendUnFragment(Request) && Request.Headers["HX-Target"] == Cible) return Partial(VueResultats, Vue);
        Fenetre = OuvrirFenetre();
        return Page();
    }

    public Task<IActionResult> OnPostDemandeAsync() => DeciderAsync(demande: true);

    public Task<IActionResult> OnPostAccesAsync() => DeciderAsync(demande: false);

    private async Task<IActionResult> DeciderAsync(bool demande)
    {
        var action = VueAccesEnLigne.LireAction(Decision);
        var cible = demande ? DemandeId : ClientId;
        if (action is not { } a || cible is not { } id
            || demande != (a is ActionAcces.Activer or ActionAcces.Refuser)) return BadRequest();

        var motif = VueFicheClient.NettoyerMotif(Motif);
        if (motif is null || motif.Length < VueAccesEnLigne.MotifMin || motif.Length > VueAccesEnLigne.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VueAccesEnLigne.MotifMin} et {VueAccesEnLigne.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        var retour = VueAccesEnLigne.Adresse(VueAccesEnLigne.LireFiltre(Etat), VueMesClients.NettoyerRecherche(Q), Math.Max(1, NumeroPage ?? 1));
        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var resultat = a switch
                {
                    ActionAcces.Activer => await api.TraiterDemandeAccesAsync(Conseiller, id, DecisionDemande.Activer, motif!, HttpContext.RequestAborted),
                    ActionAcces.Refuser => await api.TraiterDemandeAccesAsync(Conseiller, id, DecisionDemande.Refuser, motif!, HttpContext.RequestAborted),
                    ActionAcces.Geler => await api.ChangerAccesEnLigneAsync(Conseiller, id, DecisionAcces.Geler, motif!, HttpContext.RequestAborted),
                    _ => await api.ChangerAccesEnLigneAsync(Conseiller, id, DecisionAcces.Reactiver, motif!, HttpContext.RequestAborted),
                };
                if (resultat == ResultatAcces.Introuvable) return NotFound();
                journal.LogInformation("Accès en ligne : {Action} sur {Cible} par {Login} ({Resultat})", a, id, User.Login(), resultat);
                TempData[Toast.Cle] = VueAccesEnLigne.Toast(a, resultat);
                return Redirect(retour);
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Décision d'accès en ligne impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            }
        }

        // Fenêtre rouverte avec les erreurs (le motif saisi est conservé).
        await ChargerAsync();
        Fenetre = OuvrirFenetre();
        if (Fenetre is null && !Vue.EnErreur) return Redirect(retour);
        return Page();
    }

    private FenetreAccesVue? OuvrirFenetre()
    {
        if (Vue.EnErreur || VueAccesEnLigne.LireAction(Decision) is not { } a) return null;
        if (DemandeId is { } d) return Vue.FenetreDemande(d, a);
        if (ClientId is { } c) return Vue.FenetreAcces(c, a);
        return null;
    }

    private async Task ChargerAsync()
    {
        var filtre = VueAccesEnLigne.LireFiltre(Etat);
        var texte = VueMesClients.NettoyerRecherche(Q);
        var page = Math.Max(1, NumeroPage ?? 1);
        try
        {
            var r = await api.ListerAccesAsync(User.EmployeId(), new RechercheAcces(filtre, texte, page, VueAccesEnLigne.TaillePage), HttpContext.RequestAborted);
            Vue = VueAccesEnLigne.Depuis(r, filtre, texte, horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Accès en ligne indisponibles (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueAccesEnLigne.Erreur(e, reference, filtre, texte, page);
        }
    }
}
