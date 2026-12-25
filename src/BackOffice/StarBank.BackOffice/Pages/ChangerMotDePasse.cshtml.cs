using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Securite;

namespace StarBank.BackOffice.Pages;

/// <summary>
/// Changement du mot de passe provisoire, après mot de passe et second facteur réussis. L'employé n'a aucune session de
/// back-office : la page est anonyme et ne s'ouvre qu'avec le cookie d'attente (poste identique, 10 minutes). Le jeton
/// provisoire de l'API Core reste côté serveur. Au succès, la session de l'API est fermée et l'employé se reconnecte
/// normalement avec son nouveau mot de passe.
/// </summary>
[EnableRateLimiting(LimiteConnexion.Nom)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ChangerMotDePasseModel(
    IChangementMotDePasseApi api,
    ChangementsMotDePasseEnAttente enAttente,
    ReseauInterne reseau,
    TimeProvider horloge,
    ILogger<ChangerMotDePasseModel> journal) : PageModel
{
    public const string MessageIndisponible = ConnexionModel.MessageIndisponible;
    public const string MessageAncienIncorrect = "Le mot de passe actuel est incorrect.";

    [BindProperty] public string? AncienMotDePasse { get; set; }
    [BindProperty] public string? NouveauMotDePasse { get; set; }
    [BindProperty] public string? Confirmation { get; set; }

    public string? LoginEnAttente { get; private set; }
    public IReadOnlyList<string> Erreurs { get; private set; } = [];
    public IReadOnlyList<string> Regles => PolitiqueMotDePasse.Regles;

    public async Task<IActionResult> OnGetAsync()
    {
        var attente = await CouranteAsync();
        if (attente is null) return RedirectToPage("/Connexion", new { motif = ConnexionModel.MotifChangementExpire });
        LoginEnAttente = attente.Employe.Login;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var attente = await CouranteAsync();
        if (attente is null) return await ExpirerAsync();
        LoginEnAttente = attente.Employe.Login;

        var erreurs = PolitiqueMotDePasse.Verifier(AncienMotDePasse, NouveauMotDePasse, Confirmation);
        if (erreurs.Count > 0) return Refuser(erreurs);

        ResultatChangementMotDePasse resultat;
        try
        {
            resultat = await api.ChangerAsync(attente.Jeton, AncienMotDePasse!, NouveauMotDePasse!, ct);
        }
        catch (ApiCoreException e) when (e.EstRefusMetier && !string.IsNullOrWhiteSpace(e.Probleme?.Detail))
        {
            return Refuser([e.Probleme!.Detail!]);
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "API Core indisponible pendant le changement du mot de passe de {Login} ({Statut})", attente.Employe.Login, e.CodeAffiche);
            return Refuser([MessageIndisponible]);
        }

        switch (resultat)
        {
            case ResultatChangementMotDePasse.Change:
                journal.LogInformation("Mot de passe provisoire changé pour {Login}", attente.Employe.Login);
                // L'API a déjà fermé toutes ses sessions (jeton provisoire compris) : rien à fermer de plus.
                await QuitterAsync(attente, fermerSessionApi: false, ct);
                Response.Cookies.Append(ConnexionModel.CookieIdentifiant, attente.Employe.Login, new CookieOptions
                {
                    HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/",
                    Expires = horloge.GetUtcNow().AddDays(30), IsEssential = true
                });
                return RedirectToPage("/Connexion", new { motif = ConnexionModel.MotifMotDePasseChange });
            case ResultatChangementMotDePasse.SessionExpiree:
                journal.LogWarning("Changement du mot de passe de {Login} : jeton provisoire refusé par l'API Core", attente.Employe.Login);
                return await ExpirerAsync();
            default:
                journal.LogWarning("Ancien mot de passe refusé pour {Login} depuis {AdresseIp}", attente.Employe.Login, attente.AdresseIp);
                if (await enAttente.CompterEchecAsync(Request.Cookies[ChangementsMotDePasseEnAttente.Cookie])) return Refuser([MessageAncienIncorrect]);
                journal.LogWarning("Changement du mot de passe de {Login} annulé : trop d'essais", attente.Employe.Login);
                await QuitterAsync(attente, ct);
                return RedirectToPage("/Connexion", new { motif = ConnexionModel.MotifChangementExpire });
        }
    }

    /// <summary>« Annuler » : la session provisoire est fermée dans l'API et l'employé revient à la connexion.</summary>
    public async Task<IActionResult> OnPostAnnulerAsync(CancellationToken ct)
    {
        var attente = await CouranteAsync();
        if (attente is not null) await QuitterAsync(attente, ct);
        else EffacerCookie();
        return RedirectToPage("/Connexion");
    }

    private Task<ChangementsMotDePasseEnAttente.Attente?> CouranteAsync() =>
        enAttente.LireAsync(Request.Cookies[ChangementsMotDePasseEnAttente.Cookie], reseau.Identifier(HttpContext.Connection.RemoteIpAddress).Adresse);

    private async Task<IActionResult> ExpirerAsync()
    {
        if (Request.Cookies.TryGetValue(ChangementsMotDePasseEnAttente.Cookie, out var id)) await enAttente.FermerAsync(id);
        EffacerCookie();
        return RedirectToPage("/Connexion", new { motif = ConnexionModel.MotifChangementExpire });
    }

    /// <summary>Oublie l'attente et ferme la session provisoire de l'API (au mieux : le jeton expire de toute façon).</summary>
    private Task QuitterAsync(ChangementsMotDePasseEnAttente.Attente attente, CancellationToken ct) =>
        QuitterAsync(attente, fermerSessionApi: true, ct);

    private async Task QuitterAsync(ChangementsMotDePasseEnAttente.Attente attente, bool fermerSessionApi, CancellationToken ct)
    {
        if (Request.Cookies.TryGetValue(ChangementsMotDePasseEnAttente.Cookie, out var id)) await enAttente.FermerAsync(id);
        EffacerCookie();
        if (!fermerSessionApi) return;
        try
        {
            await api.FermerSessionAsync(attente.Jeton, ct);
        }
        catch (ApiCoreException e)
        {
            journal.LogWarning(e, "Session provisoire de {Login} non fermée dans l'API Core ({Statut})", attente.Employe.Login, e.CodeAffiche);
        }
    }

    private void EffacerCookie() =>
        Response.Cookies.Delete(ChangementsMotDePasseEnAttente.Cookie, new CookieOptions { Secure = true, Path = "/" });

    /// <summary>Les trois champs ne sont jamais réaffichés.</summary>
    private PageResult Refuser(IReadOnlyList<string> erreurs)
    {
        Erreurs = erreurs;
        AncienMotDePasse = NouveauMotDePasse = Confirmation = null;
        ModelState.Clear();
        return Page();
    }
}
