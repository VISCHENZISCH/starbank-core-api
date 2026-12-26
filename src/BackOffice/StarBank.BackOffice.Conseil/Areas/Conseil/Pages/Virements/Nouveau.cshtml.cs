using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Conseil.Virements;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Virements;

/// <summary>
/// Faire un virement depuis un compte du portefeuille, vers un autre compte de la banque :
/// 1. choix du compte à débiter (sans ?compte=) ; 2. saisie ; 3. vérification (fenêtre, POST « Verifier ») ;
/// 4. enregistrement (POST « Confirmer », puis redirection). L'argent ne bouge qu'après la validation d'un comptable.
/// La clé tirée à la vérification empêche un double envoi de faire deux virements.
/// </summary>
public class NouveauModel(IClientsApi api, ILogger<NouveauModel> journal) : PageModel
{
    public const string CleSucces = "sb:virement";
    public const int ResultatsChoix = 8;

    [BindProperty(SupportsGet = true, Name = "compte")] public string? Compte { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }

    [BindProperty] public string? Destination { get; set; }
    [BindProperty] public string? Beneficiaire { get; set; }
    [BindProperty] public string? Montant { get; set; }
    [BindProperty] public string? Libelle { get; set; }
    [BindProperty] public Guid? Cle { get; set; }

    public VueVirement? Vue { get; private set; }
    public IReadOnlyList<CompteChoixVue> Choix { get; private set; } = [];

    /// <summary>Demande validée, montrée dans la fenêtre de vérification.</summary>
    public DemandeVirement? Demande { get; private set; }

    /// <summary>Fenêtre « Virement enregistré » : référence et montant.</summary>
    public (string Reference, string Montant)? Succes { get; private set; }

    public string? ErreurAction { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private Acteur Conseiller => new(User.EmployeId(), User.Login());
    private SaisieVirement Saisie => new(Destination, Beneficiaire, Montant, Libelle);

    public async Task<IActionResult> OnGetAsync()
    {
        if (string.IsNullOrWhiteSpace(Compte)) return await ChoisirAsync();
        var (introuvable, detail) = await LireAsync();
        if (introuvable) return NotFound();
        if (detail is not null && TempData[CleSucces] is string succes && succes.Split('|') is [var pour, var reference, var montant]
            && pour == detail.Compte.Numero)
            Succes = (reference, montant);
        return Page();
    }

    public async Task<IActionResult> OnPostVerifierAsync()
    {
        var (introuvable, detail) = await LireAsync();
        if (introuvable) return NotFound();
        if (detail is null || Vue!.Empechement is not null) return Page();
        Demande = Valider(detail, Guid.NewGuid());
        return Page();
    }

    /// <summary>« Revenir » depuis la vérification : le formulaire, tel que saisi.</summary>
    public async Task<IActionResult> OnPostModifierAsync() => (await LireAsync()).Introuvable ? NotFound() : Page();

    public async Task<IActionResult> OnPostConfirmerAsync()
    {
        if (Cle is not { } cle || cle == Guid.Empty) return BadRequest();
        var (introuvable, detail) = await LireAsync();
        if (introuvable) return NotFound();
        if (detail is null || Valider(detail, cle) is not { } demande) return Page();

        try
        {
            var r = await api.VirerAsync(Conseiller, demande, HttpContext.RequestAborted);
            if (r.Issue == IssueVirement.Introuvable) return NotFound();
            if (r.Issue == IssueVirement.Refuse)
            {
                ErreurAction = r.Refus;
                return Page();
            }
            journal.LogInformation("Virement {Reference} enregistré depuis le compte {Numero} par {Login}", r.Reference, demande.NumeroSource, User.Login());
            TempData[CleSucces] = string.Join('|', demande.NumeroSource, r.Reference, Format.Francs(demande.Montant));
            return Redirect(VueVirement.Adresse(demande.NumeroSource));
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Virement impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            return Page();
        }
    }

    private DemandeVirement? Valider(DetailCompte detail, Guid cle)
    {
        var v = VueVirement.Valider(Saisie, detail, cle);
        foreach (var (champ, message) in v.Erreurs) ModelState.AddModelError(champ, message);
        return v.Demande;
    }

    private async Task<IActionResult> ChoisirAsync()
    {
        try
        {
            var r = await api.ListerComptesAsync(User.EmployeId(),
                new RechercheComptes(null, StatutCompte.Actif, VueMesClients.NettoyerRecherche(Q), 1, ResultatsChoix), HttpContext.RequestAborted);
            Choix = r.Comptes.Select(VueVirement.Choix).ToList();
        }
        catch (ApiCoreException e)
        {
            Incident(e);
        }
        return Page();
    }

    private async Task<(bool Introuvable, DetailCompte? Detail)> LireAsync()
    {
        if (string.IsNullOrWhiteSpace(Compte) || Compte.Length > VueVirement.NumeroMax) return (true, null);
        try
        {
            var detail = await api.LireCompteAsync(Conseiller, Compte.Trim(), HttpContext.RequestAborted);
            if (detail is not null) Vue = VueVirement.Depuis(detail);
            return (detail is null, detail);
        }
        catch (ApiCoreException e)
        {
            Incident(e);
            return (false, null);
        }
    }

    private void Incident(ApiCoreException e)
    {
        ReferenceIncident = Format.ReferenceIncident();
        journal.LogError(e, "Virement : API Core indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
        MessageErreur = VueFicheClient.MessageErreur(e);
    }
}
