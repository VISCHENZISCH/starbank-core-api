using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Conseil.Ouvertures;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Clients;

/// <summary>
/// Nouveau client, en trois étapes rendues par le serveur :
/// 1. identité, coordonnées et compte principal (?type=pro pour un professionnel) ;
/// 2. vérification (fenêtre, POST « Verifier ») ; 3. confirmation (POST « Confirmer », redirection, fenêtre « Client créé »).
/// La clé d'idempotence, tirée à la vérification, empêche un double envoi de créer deux clients.
/// Un doublon (même téléphone, e-mail ou pièce) renvoie au formulaire avec un lien vers la fiche existante.
/// Depuis une demande d'ouverture du site (?demande=…), le formulaire est déjà rempli et la création accepte la demande.
/// Aucune donnée personnelle n'est écrite dans le journal applicatif.
/// </summary>
public class NouveauModel(IClientsApi api, IOuverturesApi ouvertures, TimeProvider horloge, ILogger<NouveauModel> journal) : PageModel
{
    public const string CleSucces = "sb:nouveau-client";
    private const string OrigineDemande = "demande";

    [BindProperty(SupportsGet = true, Name = "type")]
    public string? CodeType { get; set; }

    /// <summary>Demande d'ouverture du site à l'origine de la création.</summary>
    [BindProperty(SupportsGet = true, Name = "demande")]
    public Guid? DemandeId { get; set; }

    [BindProperty] public string? Civilite { get; set; }
    [BindProperty] public string? Prenom { get; set; }
    [BindProperty] public string? Nom { get; set; }
    [BindProperty] public string? DateNaissance { get; set; }
    [BindProperty] public string? Piece { get; set; }
    [BindProperty] public string? NumeroPiece { get; set; }
    [BindProperty] public string? RaisonSociale { get; set; }
    [BindProperty] public string? Rccm { get; set; }
    [BindProperty] public string? Telephone { get; set; }
    [BindProperty] public string? Email { get; set; }
    [BindProperty] public string? Adresse { get; set; }
    [BindProperty] public string? Compte { get; set; }
    [BindProperty] public bool PieceVerifiee { get; set; }
    [BindProperty] public Guid? Cle { get; set; }

    public EtapeNouveauClient Etape { get; private set; } = EtapeNouveauClient.Saisie;
    public VueNouveauClient Vue { get; private set; } = null!;

    /// <summary>Demande validée, montrée dans la fenêtre de vérification.</summary>
    public DemandeClient? Demande { get; private set; }

    /// <summary>Fenêtre « Client créé ».</summary>
    public (Guid Id, string Numero, string Compte, string Nom, string LibelleCompte, bool CodeEnvoye)? Succes { get; private set; }

    /// <summary>Doublon signalé par l'API : champ en cause et client existant.</summary>
    public (string Champ, string Nom, string Numero, string Href)? Doublon { get; private set; }

    public string? ErreurAction { get; private set; }

    private TypeClient Type => DemandeId is null ? VueNouveauClient.LireType(CodeType) : TypeClient.Particulier;

    private DateOnly Aujourdhui => DateOnly.FromDateTime(Format.EnAgence(horloge.GetUtcNow()).DateTime);

    private SaisieClient Saisie => new(Prenom, Nom, DateNaissance, Piece, NumeroPiece, RaisonSociale, Rccm, Telephone, Email, Adresse, Compte, PieceVerifiee, Civilite, DemandeId);

    private Acteur Conseiller => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync()
    {
        if (TempData[CleSucces] is string succes && succes.Split('|') is [var id, var numero, var compte, var libelle, var nom, var origine]
            && Guid.TryParse(id, out var clientId))
        {
            Succes = (clientId, numero, compte, nom, libelle, origine == OrigineDemande);
            Etape = EtapeNouveauClient.Confirmation;
        }
        else if (DemandeId is { } demande && !await PreremplirAsync(demande))
        {
            TempData[Toast.Cle] = Ouvertures.IndexModel.MessageDejaTraitee;
            return Redirect(LiensConseil.Ouvertures);
        }
        Vue = VueNouveauClient.Depuis(Type, Saisie, Aujourdhui);
        return Page();
    }

    /// <summary>Reprend ce que la personne a déclaré sur le site ; faux si la demande n'est plus à traiter.</summary>
    private async Task<bool> PreremplirAsync(Guid demande)
    {
        try
        {
            if (await ouvertures.LireAsync(demande, HttpContext.RequestAborted) is not { } o) return false;
            Civilite = o.Civilite?.ToString();
            Prenom = o.Prenom;
            Nom = o.Nom;
            DateNaissance = o.DateNaissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Telephone = VueOuvertures.Telephone(o.Telephone);
            Email = o.Email;
            Adresse = o.Ville;
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Demande d'ouverture illisible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
        }
        return true;
    }

    /// <summary>Étape 1 → 2 : la fenêtre de vérification s'ouvre si la saisie est valide.</summary>
    public IActionResult OnPostVerifier()
    {
        Vue = VueNouveauClient.Depuis(Type, Saisie, Aujourdhui);
        var validation = VueNouveauClient.Valider(Type, Saisie, Guid.NewGuid(), Aujourdhui);
        if (Rapporter(validation)) return Page();
        Demande = validation.Demande;
        Etape = EtapeNouveauClient.Verification;
        return Page();
    }

    /// <summary>« Revenir » depuis la fenêtre de vérification : le formulaire, tel que saisi.</summary>
    public IActionResult OnPostModifier()
    {
        Vue = VueNouveauClient.Depuis(Type, Saisie, Aujourdhui);
        return Page();
    }

    /// <summary>Étape 2 → 3 : création par l'API, puis redirection (PRG).</summary>
    public async Task<IActionResult> OnPostConfirmerAsync()
    {
        if (Cle is not { } cle || cle == Guid.Empty) return BadRequest();
        Vue = VueNouveauClient.Depuis(Type, Saisie, Aujourdhui);
        var validation = VueNouveauClient.Valider(Type, Saisie, cle, Aujourdhui);
        if (Rapporter(validation)) return Page();

        var demande = validation.Demande!;
        try
        {
            var r = await api.CreerClientAsync(Conseiller, demande, HttpContext.RequestAborted);
            switch (r.Issue)
            {
                case IssueCreationClient.Doublon when r.Existant is { } existant:
                    Doublon = (r.Champ ?? "coordonnées", existant.NomComplet, existant.NumeroClient, LiensConseil.FicheClient(existant.Id));
                    return Page();
                case IssueCreationClient.Cree when r.ClientId is { } id:
                    journal.LogInformation("Client {ClientId} ({Type}) créé par {Login}, clé {Cle}", id, demande.Type, User.Login(), cle);
                    TempData[CleSucces] = string.Join('|', id, r.NumeroClient, r.Compte,
                        VueNouveauClient.LibelleCompte(demande.ComptePrincipal).ToLowerInvariant(), VueNouveauClient.NomComplet(demande).Replace('|', ' '),
                        demande.DemandeId is null ? "" : OrigineDemande);
                    return Redirect(VueNouveauClient.Adresse(demande.Type));
                default:
                    ErreurAction = r.Refus ?? "L'API Core a refusé la création du client.";
                    return Page();
            }
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Création de client impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            return Page();
        }
    }

    /// <returns>true s'il y a des erreurs (ajoutées au ModelState, champ par champ).</returns>
    private bool Rapporter(ValidationClient v)
    {
        foreach (var (champ, message) in v.Erreurs) ModelState.AddModelError(champ, message);
        return v.Erreurs.Count > 0;
    }
}
