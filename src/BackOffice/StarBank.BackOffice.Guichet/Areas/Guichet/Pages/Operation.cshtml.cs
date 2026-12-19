using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Guichet.Operations;

namespace StarBank.BackOffice.Guichet.Areas.Guichet.Pages;

/// <summary>
/// Dépôt ou retrait d'espèces (?sens=depot|retrait), en quatre étapes rendues par le serveur :
/// 1. choix du compte (sans ?compte=) ; 2. montant, pièce présentée (retrait) et motif ;
/// 3. vérification (fenêtre, POST « Verifier ») ; 4. confirmation (POST « Confirmer », puis redirection et fenêtre de succès).
/// Aucune opération sans caisse ouverte (ni après sa clôture) : la page renvoie alors vers la Caisse.
/// Au-delà de 1 000 000 F, l'opération part en attente de validation par la comptabilité.
/// La clé d'idempotence, tirée à la vérification, empêche un double envoi de créer deux opérations.
/// Ni le motif ni le numéro de pièce ne sont écrits dans le journal applicatif.
/// </summary>
public class OperationModel(IGuichetApi api, ILogger<OperationModel> journal) : PageModel
{
    public const string CleSucces = "sb:guichet-operation";
    public const int ResultatsChoix = 8;

    [BindProperty(SupportsGet = true, Name = "sens")]
    public string? CodeSens { get; set; }

    [BindProperty(SupportsGet = true, Name = "compte")]
    public string? NumeroCompte { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    [BindProperty] public string? Montant { get; set; }
    [BindProperty] public string? Piece { get; set; }
    [BindProperty] public string? NumeroPiece { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }
    [BindProperty] public Guid? Cle { get; set; }

    public SensGuichet Sens { get; private set; }
    public EtapeOperation Etape { get; private set; } = EtapeOperation.Saisie;
    public VueOperation? Vue { get; private set; }
    public IReadOnlyList<CompteChoixVue> Choix { get; private set; } = [];

    /// <summary>Demande validée, montrée dans la fenêtre de vérification.</summary>
    public DemandeOperation? Demande { get; private set; }

    public SuccesOperationVue? Succes { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    /// <summary>La caisse du jour n'est pas ouverte (ou est clôturée) : le formulaire est remplacé par un message avec un lien vers la Caisse.</summary>
    public bool CaisseFermee { get; private set; }

    public string MessageCaisseFermee { get; private set; } = MessageNonOuverte;

    private const string MessageNonOuverte = "La caisse n'est pas ouverte : ouvrez-la avant de saisir un dépôt ou un retrait.";
    private const string MessageCloturee = "La caisse d'aujourd'hui est clôturée : plus aucune opération n'est possible aujourd'hui.";
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private Guichetier Guichetier => new(User.EmployeId(), User.Login());

    private SaisieOperation Saisie => new(Montant, Piece, NumeroPiece, Motif);

    public async Task<IActionResult> OnGetAsync()
    {
        if (LiensGuichet.LireSens(CodeSens) is not { } sens) return BadRequest();
        Sens = sens;
        if (string.IsNullOrWhiteSpace(NumeroCompte)) return await ChoisirCompteAsync();

        var (introuvable, compte) = await LireAsync(NumeroCompte);
        if (introuvable) return NotFound();
        if (compte is null) return Page();
        var caisseOk = await ControlerCaisseAsync();
        if (!caisseOk) return Page();

        Succes = VueOperation.LireSucces(TempData[CleSucces] as string, sens, compte.Numero);
        if (Succes is not null) Etape = EtapeOperation.Confirmation;
        // Dépôt initial attendu : le montant est proposé (modifiable) ; il n'est jamais imposé.
        var propose = sens == SensGuichet.Depot && compte.DepotInitialAttendu is { } attendu
            ? attendu.ToString("0", CultureInfo.InvariantCulture) : null;
        if (propose is not null) Montant = propose;
        Vue = VueOperation.Depuis(compte, sens, new SaisieOperation(propose, null, null, null));
        return Page();
    }

    /// <summary>Étape 2 → 3 : la fenêtre de vérification s'ouvre si la saisie est valide.</summary>
    public async Task<IActionResult> OnPostVerifierAsync()
    {
        var (resultat, compte) = await PreparerPostAsync();
        if (resultat is not null) return resultat;

        var validation = VueOperation.Valider(Saisie, Sens, compte!, Guid.NewGuid());
        Vue = VueOperation.Depuis(compte!, Sens, Saisie);
        if (!await ControlerCaisseAsync() || CaisseFermee) return Page();
        if (Rapporter(validation) || Vue.Bloque) return Page();

        Demande = validation.Demande;
        Etape = EtapeOperation.Verification;
        return Page();
    }

    /// <summary>« Revenir » depuis la fenêtre de vérification : le formulaire, tel que saisi.</summary>
    public async Task<IActionResult> OnPostModifierAsync()
    {
        var (resultat, compte) = await PreparerPostAsync();
        if (resultat is not null) return resultat;
        Vue = VueOperation.Depuis(compte!, Sens, Saisie);
        return Page();
    }

    /// <summary>Étape 3 → 4 : enregistrement par l'API, puis redirection (PRG).</summary>
    public async Task<IActionResult> OnPostConfirmerAsync()
    {
        if (Cle is not { } cle || cle == Guid.Empty) return BadRequest();
        var (resultat, compte) = await PreparerPostAsync();
        if (resultat is not null) return resultat;

        var validation = VueOperation.Valider(Saisie, Sens, compte!, cle);
        Vue = VueOperation.Depuis(compte!, Sens, Saisie);
        if (Rapporter(validation) || Vue.Bloque) return Page();

        var demande = validation.Demande!;
        if (!Confirme)
        {
            // La fenêtre reste ouverte, avec la même clé : la case n'a pas été cochée.
            ConfirmationManquante = true;
            Demande = demande;
            Etape = EtapeOperation.Verification;
            return Page();
        }

        try
        {
            var r = await api.EnregistrerAsync(Guichetier, demande, HttpContext.RequestAborted);
            switch (r.Issue)
            {
                case IssueOperation.Introuvable:
                    return NotFound();
                case IssueOperation.CaisseFermee:
                    CaisseFermee = true;
                    MessageCaisseFermee = r.Refus ?? MessageNonOuverte;
                    return Page();
                case IssueOperation.Refusee:
                    ErreurAction = r.Refus ?? "L'API Core a refusé l'opération.";
                    return Page();
            }

            journal.LogInformation("Opération {Reference} ({Sens}, {Issue}) de {Montant} F sur {Compte} par {Login}, clé {Cle}",
                r.Reference, demande.Sens, r.Issue, demande.Montant, demande.Compte, User.Login(), cle);
            TempData[CleSucces] = VueOperation.EcrireSucces(Sens, compte!.Numero, r, demande.Montant);
            return Redirect(LiensGuichet.NouvelleOperation(Sens, compte.Numero));
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Opération au guichet impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = e.EstRefusMetier && e.Probleme?.Detail is { Length: > 0 } detail
                ? detail
                : $"{VueCaisse.MessageErreurApi(e)} Référence : {reference}.";
            // La fenêtre reste ouverte avec la MÊME clé : si l'API a enregistré l'opération sans que la réponse arrive
            // (délai, coupure), un nouvel essai est reconnu comme rejeu au lieu de créer une seconde opération.
            Demande = demande;
            Etape = EtapeOperation.Verification;
            return Page();
        }
    }

    /// <summary>Lit le statut de la caisse du jour ; false si l'API est indisponible (le bandeau d'erreur est préparé).</summary>
    private async Task<bool> ControlerCaisseAsync()
    {
        try
        {
            var caisse = await api.LireCaisseAsync(Guichetier, HttpContext.RequestAborted);
            if (caisse.Statut == StatutCaisse.Ouverte) return true;
            CaisseFermee = true;
            MessageCaisseFermee = caisse.Statut == StatutCaisse.Cloturee ? MessageCloturee : MessageNonOuverte;
            return true;
        }
        catch (ApiCoreException e)
        {
            Incident(e);
            return false;
        }
    }

    /// <summary>Sens et compte des requêtes POST : 400 sans eux, 404 si le compte n'existe pas.</summary>
    private async Task<(IActionResult? Resultat, CompteGuichet? Compte)> PreparerPostAsync()
    {
        if (LiensGuichet.LireSens(CodeSens) is not { } sens || string.IsNullOrWhiteSpace(NumeroCompte)) return (BadRequest(), null);
        Sens = sens;
        var (introuvable, compte) = await LireAsync(NumeroCompte);
        if (introuvable) return (NotFound(), null);
        if (compte is null) return (Page(), null);
        return (null, compte);
    }

    /// <returns>true s'il y a des erreurs (ajoutées au ModelState, champ par champ).</returns>
    private bool Rapporter(ValidationOperation v)
    {
        foreach (var (champ, message) in v.Erreurs) ModelState.AddModelError(champ, message);
        return v.Erreurs.Count > 0;
    }

    private async Task<IActionResult> ChoisirCompteAsync()
    {
        Etape = EtapeOperation.Compte;
        try
        {
            var comptes = await api.RechercherComptesAsync(Guichetier, VueComptesGuichet.NettoyerRecherche(Q), HttpContext.RequestAborted);
            Choix = comptes.Take(ResultatsChoix).Select(VueOperation.Choix).ToList();
        }
        catch (ApiCoreException e)
        {
            Incident(e);
        }
        return Page();
    }

    private async Task<(bool Introuvable, CompteGuichet? Compte)> LireAsync(string numero)
    {
        try
        {
            var compte = await api.LireCompteAsync(Guichetier, numero, HttpContext.RequestAborted);
            return (compte is null, compte);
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
        journal.LogError(e, "Guichet : API Core indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
        MessageErreur = VueCaisse.MessageErreurApi(e);
    }
}
