using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Clients;

/// <summary>
/// Ouvrir un compte (Ouvrir-compte.dc.html), en quatre étapes rendues par le serveur :
/// 1. choix du client (sans ?client=) ; 2. type et détails ; 3. vérification (fenêtre, POST « Verifier ») ;
/// 4. confirmation (POST « Confirmer », puis redirection et fenêtre « Compte créé »).
/// La clé d'idempotence, tirée à la vérification, empêche un double envoi d'ouvrir deux comptes.
/// Le motif n'est jamais écrit dans le journal applicatif (il peut contenir des données personnelles).
/// </summary>
public class OuvrirCompteModel(IClientsApi api, ILogger<OuvrirCompteModel> journal) : PageModel
{
    public const string CleSucces = "sb:ouverture";
    public const int ResultatsChoix = 8;

    [BindProperty(SupportsGet = true, Name = "client")]
    public Guid? Client { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    [BindProperty] public string? Type { get; set; }
    [BindProperty] public string? Intitule { get; set; }
    [BindProperty] public string? Origine { get; set; }
    [BindProperty] public string? Depot { get; set; }
    [BindProperty] public string? Justificatif { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public Guid? Cle { get; set; }

    public EtapeOuverture Etape { get; private set; } = EtapeOuverture.Details;
    public VueOuvertureCompte? Vue { get; private set; }
    public IReadOnlyList<ClientChoixVue> Choix { get; private set; } = [];

    /// <summary>Demande validée, montrée dans la fenêtre de vérification.</summary>
    public DemandeOuverture? Demande { get; private set; }

    /// <summary>Fenêtre « Compte créé » : numéro, type en minuscules, montant.</summary>
    public (string Numero, string Type, string Montant)? Succes { get; private set; }

    public string? ErreurAction { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private Acteur Conseiller => new(User.EmployeId(), User.Login());

    private SaisieOuverture Saisie => new(Type, Intitule, Origine, Depot, Justificatif, Motif);

    public async Task<IActionResult> OnGetAsync()
    {
        if (Client is not { } id) return await ChoisirClientAsync();

        var fiche = await LireAsync(id);
        if (fiche.Introuvable) return NotFound();
        if (fiche.Fiche is null) return Page();

        if (TempData[CleSucces] is string succes && succes.Split('|') is [var pour, var numero, var type, var montant] && pour == id.ToString())
        {
            Succes = (numero, type, montant);
            Etape = EtapeOuverture.Confirmation;
        }
        Vue = VueOuvertureCompte.Depuis(fiche.Fiche, new SaisieOuverture(null, null, null, null, null, null));
        Intitule = Vue.Intitule;
        return Page();
    }

    /// <summary>Étape 2 → 3 : la fenêtre de vérification s'ouvre si la saisie est valide.</summary>
    public async Task<IActionResult> OnPostVerifierAsync()
    {
        if (Client is not { } id) return BadRequest();
        var fiche = await LireAsync(id);
        if (fiche.Introuvable) return NotFound();
        if (fiche.Fiche is null) return Page();

        var validation = VueOuvertureCompte.Valider(Saisie, fiche.Fiche, Guid.NewGuid());
        Vue = VueOuvertureCompte.Depuis(fiche.Fiche, Saisie);
        if (Rapporter(validation)) return Page();

        Demande = validation.Demande;
        Etape = EtapeOuverture.Verification;
        return Page();
    }

    /// <summary>« Revenir » depuis la fenêtre de vérification : le formulaire, tel que saisi.</summary>
    public async Task<IActionResult> OnPostModifierAsync()
    {
        if (Client is not { } id) return BadRequest();
        var fiche = await LireAsync(id);
        if (fiche.Introuvable) return NotFound();
        if (fiche.Fiche is not null) Vue = VueOuvertureCompte.Depuis(fiche.Fiche, Saisie);
        return Page();
    }

    /// <summary>Étape 3 → 4 : ouverture par l'API, puis redirection (PRG).</summary>
    public async Task<IActionResult> OnPostConfirmerAsync()
    {
        if (Client is not { } id || Cle is not { } cle || cle == Guid.Empty) return BadRequest();
        var fiche = await LireAsync(id);
        if (fiche.Introuvable) return NotFound();
        if (fiche.Fiche is null) return Page();

        var validation = VueOuvertureCompte.Valider(Saisie, fiche.Fiche, cle);
        Vue = VueOuvertureCompte.Depuis(fiche.Fiche, Saisie);
        if (Rapporter(validation)) return Page();

        var demande = validation.Demande!;
        try
        {
            var resultat = await api.OuvrirCompteAsync(Conseiller, demande, HttpContext.RequestAborted);
            switch (resultat.Issue)
            {
                case IssueOuverture.Introuvable:
                    return NotFound();
                case IssueOuverture.Refuse:
                    ErreurAction = resultat.Refus ?? "L'API Core a refusé l'ouverture.";
                    return Page();
            }

            journal.LogInformation("Compte {Numero} ({Type}) ouvert pour le client {ClientId} par {Login}, clé {Cle}",
                resultat.Numero, demande.Type, id, User.Login(), cle);
            TempData[CleSucces] = string.Join('|', id, resultat.Numero,
                VueOuvertureCompte.LibelleType(demande.Type).ToLowerInvariant(), Format.Francs(demande.DepotInitial));
            return Redirect(VueOuvertureCompte.Adresse(id));
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Ouverture de compte impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            return Page();
        }
    }

    /// <returns>true s'il y a des erreurs (ajoutées au ModelState, champ par champ).</returns>
    private bool Rapporter(ValidationOuverture v)
    {
        foreach (var (champ, message) in v.Erreurs) ModelState.AddModelError(champ, message);
        return v.Erreurs.Count > 0;
    }

    private async Task<IActionResult> ChoisirClientAsync()
    {
        Etape = EtapeOuverture.Client;
        try
        {
            var r = await api.ListerPortefeuilleAsync(User.EmployeId(),
                new RechercheClients(FiltreClients.Tous, VueMesClients.NettoyerRecherche(Q), 1, ResultatsChoix), HttpContext.RequestAborted);
            Choix = r.Clients.Select(VueOuvertureCompte.Choix).ToList();
        }
        catch (ApiCoreException e)
        {
            Incident(e);
        }
        return Page();
    }

    private async Task<(bool Introuvable, FicheClient? Fiche)> LireAsync(Guid id)
    {
        try
        {
            var fiche = await api.LireFicheAsync(Conseiller, id, HttpContext.RequestAborted);
            return (fiche is null, fiche);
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
        journal.LogError(e, "Ouverture de compte : API Core indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
        MessageErreur = VueFicheClient.MessageErreur(e);
    }
}
