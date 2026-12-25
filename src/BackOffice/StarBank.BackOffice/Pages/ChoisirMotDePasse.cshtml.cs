using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Securite;

namespace StarBank.BackOffice.Pages;

/// <summary>
/// Mot de passe choisi avec le lien à usage unique reçu par e-mail. Le jeton est dans la partie « # » de l'adresse, que le
/// navigateur n'envoie pas : wwwroot/js/lien.js le range dans le formulaire. Ouvrir la page ne consomme pas le lien et
/// n'ouvre aucune session : l'employé se connecte ensuite, avec son second facteur.
/// </summary>
[EnableRateLimiting(LimiteConnexion.Nom)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ChoisirMotDePasseModel(
    IChoixMotDePasseApi api, ReseauInterne reseau, IOptions<PosteOptions> postes, ILogger<ChoisirMotDePasseModel> journal) : PageModel
{
    public const string MessageLienInvalide =
        "Ce lien ne fonctionne plus : il a expiré, il a déjà servi ou un autre l'a remplacé. Demandez-en un nouveau aux ressources humaines.";

    [BindProperty] public string? Jeton { get; set; }
    [BindProperty] public string? NouveauMotDePasse { get; set; }
    [BindProperty] public string? Confirmation { get; set; }

    public IReadOnlyList<string> Erreurs { get; private set; } = [];
    public IReadOnlyList<string> Regles => PolitiqueMotDePasse.ReglesSansAncien;

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        if (postes.Value.ExigerReseauInterne && !poste.Interne)
        {
            journal.LogWarning("Choix d'un mot de passe refusé hors réseau interne depuis {AdresseIp}", poste.Adresse);
            return Refuser([ConnexionModel.MessageHorsReseau]);
        }

        if (string.IsNullOrWhiteSpace(Jeton)) return Refuser([MessageLienInvalide]);
        var erreurs = PolitiqueMotDePasse.VerifierNouveau(NouveauMotDePasse, Confirmation);
        if (erreurs.Count > 0) return Refuser(erreurs);

        try
        {
            if (await api.ChoisirAsync(Jeton, NouveauMotDePasse!, ct))
            {
                journal.LogInformation("Mot de passe choisi avec un lien depuis {AdresseIp}", poste.Adresse);
                return RedirectToPage("/Connexion", new { motif = ConnexionModel.MotifMotDePasseChange });
            }
        }
        catch (ApiCoreException e) when (e.Statut == System.Net.HttpStatusCode.BadRequest)
        {
            // Le mot de passe est déjà vérifié : seul un lien mal recopié n'a pas la bonne forme.
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "API Core indisponible pendant le choix d'un mot de passe ({Statut})", e.CodeAffiche);
            return Refuser([ConnexionModel.MessagePanne(e)]);
        }

        journal.LogWarning("Lien de mot de passe refusé depuis {AdresseIp}", poste.Adresse);
        return Refuser([MessageLienInvalide]);
    }

    /// <summary>Le lien reste dans le formulaire pour corriger la saisie ; les mots de passe ne sont jamais réaffichés.</summary>
    private PageResult Refuser(IReadOnlyList<string> erreurs)
    {
        Erreurs = erreurs;
        NouveauMotDePasse = Confirmation = null;
        ModelState.Clear();
        return Page();
    }
}
