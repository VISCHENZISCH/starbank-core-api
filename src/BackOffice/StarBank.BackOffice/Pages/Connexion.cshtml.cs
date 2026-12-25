using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
/// Connexion employé en deux étapes dans le même panneau :
/// 1. identifiant et mot de passe ; 2. code à 6 chiffres de l'application d'authentification.
/// La session ne s'ouvre qu'après le code.
/// La première fois, l'étape 2 commence par l'enrôlement de l'application d'authentification (QR code et clé).
/// </summary>
[EnableRateLimiting(LimiteConnexion.Nom)]
// L'étape d'enrôlement affiche la clé du second facteur : aucune version de la page ne doit rester en cache (ni retour arrière).
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ConnexionModel(
    IAuthApi auth,
    ISecondFacteurApi secondFacteur,
    ConnexionsEnAttente enAttente,
    ChangementsMotDePasseEnAttente changements,
    ReseauInterne reseau,
    IOptions<PosteOptions> postes,
    TimeProvider horloge,
    ILogger<ConnexionModel> journal) : PageModel
{
    public const string CookieIdentifiant = "__Host-starbank-id";
    public static readonly TimeSpan DureeSession = TimeSpan.FromHours(8);

    /// <summary>Étape 1 : un seul message, que l'identifiant ou le mot de passe soit faux.</summary>
    public const string MessageRefus = "Connexion refusée : identifiant ou mot de passe incorrect.";
    public const string MessageCodeRefuse = "Code incorrect. Saisissez le code affiché en ce moment dans l'application.";
    public const string MessageTropDEssais = "Trop de codes incorrects. Saisissez à nouveau votre identifiant et votre mot de passe.";
    public const string MessageExpire = "La vérification a expiré. Saisissez à nouveau votre identifiant et votre mot de passe.";
    public const string MessageIndisponible = "Le service de connexion ne répond pas. Réessayez dans un instant.";
    public const string MessageTropDeTentatives = "Trop de tentatives depuis ce poste. Patientez une minute avant de réessayer.";
    public const string MessageMotDePasseChange = "Votre mot de passe a été changé. Reconnectez-vous avec le nouveau mot de passe.";
    public const string MotifMotDePasseChange = "mot-de-passe-change";
    public const string MotifChangementExpire = "changement-expire";
    public const string MessageHorsReseau = "Connexion impossible depuis ce poste : accès réservé au réseau interne de l'agence.";
    public const string MessageSessionFermee = "Votre session a été fermée (par un administrateur, par une révocation ou à son expiration). Reconnectez-vous pour continuer.";

    [BindProperty, Required, StringLength(50)]
    public string Identifiant { get; set; } = string.Empty;

    [BindProperty, Required, StringLength(128), DataType(DataType.Password)]
    public string MotDePasse { get; set; } = string.Empty;

    /// <summary>Code de l'application d'authentification (espaces tolérés : « 470 213 »).</summary>
    [BindProperty]
    public string? Code { get; set; }

    /// <summary>« session-fermee » : l'API Core a refusé le jeton en cours de session (voir JetonRefuseMiddleware).</summary>
    [BindProperty(SupportsGet = true, Name = "motif")]
    public string? Motif { get; set; }

    [BindProperty(SupportsGet = true, Name = "retour")]
    public string? Retour { get; set; }

    /// <summary>1 : identifiant et mot de passe ; 2 : code.</summary>
    public int Etape { get; private set; } = 1;

    /// <summary>Identifiant rappelé à l'étape 2.</summary>
    public string? LoginEnAttente { get; private set; }

    /// <summary>Étape 2 d'un employé qui n'a pas encore d'application d'authentification : QR code et clé à saisir.</summary>
    public bool Enrolement { get; private set; }

    /// <summary>QR code de l'URI otpauth, en image « data: » ; seulement pendant l'enrôlement.</summary>
    public string? QrCode { get; private set; }

    /// <summary>Clé de l'enrôlement groupée par 4 caractères, pour une saisie manuelle.</summary>
    public string? CleManuelle { get; private set; }

    public string? Erreur { get; private set; }

    /// <summary>Message de succès (mot de passe changé) affiché au-dessus du formulaire.</summary>
    public string? Information { get; private set; }
    public ReseauInterne.Poste Poste { get; private set; } = new("poste inconnu", "—", false);

    /// <summary>Le code sans espaces ; null s'il ne compte pas exactement six chiffres.</summary>
    public static string? CodeSaisi(string? saisie)
    {
        var code = string.Concat((saisie ?? string.Empty).Where(c => c != ' '));
        return code.Length == 6 && code.All(char.IsAsciiDigit) ? code : null;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(RetourSur());
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        var attente = await AttenteCouranteAsync();
        if (attente is not null) PasserAuCode(attente);
        else if (Request.Cookies.TryGetValue(CookieIdentifiant, out var memorise)) Identifiant = memorise;
        if (attente is null && Motif == JetonRefuseMiddleware.Motif) Erreur = MessageSessionFermee;
        if (attente is null && Motif == MotifChangementExpire) Erreur = MessageExpire;
        if (attente is null && Motif == MotifMotDePasseChange) Information = MessageMotDePasseChange;
        return Page();
    }

    /// <summary>Étape 1 : identifiant et mot de passe.</summary>
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        await AbandonnerAttenteAsync();
        if (HorsReseau()) return Refuser(MessageHorsReseau);

        if (!ModelState.IsValid)
        {
            journal.LogInformation("Connexion refusée (saisie incomplète) depuis {AdresseIp}", Poste.Adresse);
            return Refuser(MessageRefus);
        }

        Defi? reponse;
        try
        {
            reponse = await auth.ConnexionAsync(Identifiant.Trim(), MotDePasse, ct);
        }
        catch (ApiCoreException e) when (e.EstRefusMetier && !string.IsNullOrWhiteSpace(e.Probleme?.Detail))
        {
            // Compte verrouillé, second facteur bloqué ou délai d'enrôlement dépassé : le détail de l'API dit quoi faire.
            journal.LogWarning("Connexion de {Login} refusée par l'API Core : {Detail}", Identifiant, e.Probleme!.Detail);
            return Refuser(e.Probleme!.Detail!);
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "API Core indisponible pendant la connexion de {Login} ({Statut})", Identifiant, e.CodeAffiche);
            return Refuser(MessagePanne(e));
        }

        if (reponse is null)
        {
            journal.LogWarning("Échec de connexion pour {Login} depuis {AdresseIp} (identifiants)", Identifiant, Poste.Adresse);
            return Refuser(MessageRefus);
        }

        var id = await enAttente.OuvrirAsync(reponse, Poste.Adresse);
        Response.Cookies.Append(ConnexionsEnAttente.Cookie, id, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true,
            MaxAge = ConnexionsEnAttente.Duree
        });
        journal.LogInformation("Mot de passe accepté pour {Login} depuis {AdresseIp} : {Etape} demandé", reponse.Employe.Login, Poste.Adresse, reponse.Etape);
        // Redirection : un rechargement de la page ne renvoie jamais le mot de passe.
        return RedirectToPage(new { retour = Retour });
    }

    /// <summary>Étape 2 : code de l'application d'authentification.</summary>
    public async Task<IActionResult> OnPostCodeAsync(CancellationToken ct)
    {
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        if (HorsReseau()) { await AbandonnerAttenteAsync(); return Refuser(MessageHorsReseau); }

        var attente = await AttenteCouranteAsync();
        if (attente is null) { await AbandonnerAttenteAsync(); return Refuser(MessageExpire); }

        var defi = attente.Defi;
        var code = CodeSaisi(Code);
        Authentification? reponse = null;
        try
        {
            if (code is not null) reponse = await secondFacteur.VerifierCodeAsync(defi.Jeton, code, ct);
        }
        catch (ApiCoreException e) when (e.EstRefusMetier && !string.IsNullOrWhiteSpace(e.Probleme?.Detail))
        {
            // Second facteur bloqué après trop d'erreurs : seul un administrateur peut le réinitialiser.
            journal.LogWarning("Connexion de {Login} refusée par l'API Core : second facteur bloqué", defi.Employe.Login);
            await AbandonnerAttenteAsync();
            return Refuser(e.Probleme!.Detail!);
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "API Core indisponible pendant la vérification du code de {Login} ({Statut})", defi.Employe.Login, e.CodeAffiche);
            return RefuserCode(attente, MessagePanne(e));
        }

        if (reponse is null)
        {
            journal.LogWarning("Code refusé pour {Login} depuis {AdresseIp}", defi.Employe.Login, Poste.Adresse);
            if (await enAttente.CompterEchecAsync(Request.Cookies[ConnexionsEnAttente.Cookie])) return RefuserCode(attente, MessageCodeRefuse);
            journal.LogWarning("Connexion de {Login} annulée : trop de codes incorrects", defi.Employe.Login);
            await AbandonnerAttenteAsync();
            return Refuser(MessageTropDEssais);
        }

        await AbandonnerAttenteAsync();
        if (reponse.Employe.DoitChangerMotDePasse)
        {
            // Pas de session de back-office : le jeton provisoire reste côté serveur et ne sert qu'à changer le mot de passe.
            journal.LogInformation("Connexion de {Login} : mot de passe provisoire, changement demandé", reponse.Employe.Login);
            // Un changement précédent resté en attente sur ce navigateur est oublié : un seul jeton provisoire à la fois.
            if (Request.Cookies.TryGetValue(ChangementsMotDePasseEnAttente.Cookie, out var precedent)) await changements.FermerAsync(precedent);
            var idChangement = await changements.OuvrirAsync(reponse, Poste.Adresse);
            Response.Cookies.Append(ChangementsMotDePasseEnAttente.Cookie, idChangement, new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true,
                MaxAge = ChangementsMotDePasseEnAttente.Duree
            });
            return RedirectToPage("/ChangerMotDePasse");
        }

        await OuvrirSessionAsync(reponse);
        MemoriserIdentifiant(reponse.Employe.Login);
        journal.LogInformation("Connexion de {Login} ({Role}) depuis {Poste} {AdresseIp}",
            reponse.Employe.Login, reponse.Employe.Role, Poste.Nom, Poste.Adresse);
        return LocalRedirect(RetourSur());
    }

    /// <summary>« Changer » : retour à l'étape 1.</summary>
    public async Task<IActionResult> OnPostAnnulerAsync()
    {
        await AbandonnerAttenteAsync();
        return RedirectToPage(new { retour = Retour });
    }

    /// <summary>Le quota de l'API (429) se compte par poste et ne dit rien du compte : l'annoncer évite de croire à un mot de passe faux.</summary>
    internal static string MessagePanne(ApiCoreException e) =>
        e.Statut == System.Net.HttpStatusCode.TooManyRequests ? MessageTropDeTentatives : MessageIndisponible;

    private bool HorsReseau()
    {
        if (!postes.Value.ExigerReseauInterne || Poste.Interne) return false;
        journal.LogWarning("Connexion refusée hors réseau interne depuis {AdresseIp}", Poste.Adresse);
        return true;
    }

    private Task<ConnexionsEnAttente.Attente?> AttenteCouranteAsync() =>
        enAttente.LireAsync(Request.Cookies[ConnexionsEnAttente.Cookie], Poste.Adresse);

    private async Task AbandonnerAttenteAsync()
    {
        if (!Request.Cookies.TryGetValue(ConnexionsEnAttente.Cookie, out var id)) return;
        await enAttente.FermerAsync(id);
        Response.Cookies.Delete(ConnexionsEnAttente.Cookie, new CookieOptions { Secure = true, Path = "/" });
    }

    private void PasserAuCode(ConnexionsEnAttente.Attente attente)
    {
        Etape = 2;
        LoginEnAttente = attente.Defi.Employe.Login;
        if (attente.Defi.Etape == EtapesConnexion.Enrolement && attente.Defi.Enrolement is { } enrolement)
        {
            Enrolement = true;
            QrCode = VueEnrolement.QrCodeImage(enrolement.Uri);
            CleManuelle = VueEnrolement.CleGroupee(enrolement.Secret);
        }
    }

    private async Task OuvrirSessionAsync(Authentification reponse)
    {
        var e = reponse.Employe;
        var identite = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, e.Id.ToString()),
            new Claim(ClaimTypes.Name, e.Login),
            new Claim(ClaimTypes.Role, e.Role),
            new Claim(Revendications.NomComplet, e.Nom),
            new Claim(Revendications.Matricule, e.Matricule),
            new Claim(Revendications.Poste, Poste.Nom),
        ], CookieAuthenticationDefaults.AuthenticationScheme);

        // 8 h au plus, et jamais au-delà de l'expiration du jeton de l'API Core.
        var maintenant = horloge.GetUtcNow();
        var finJeton = new DateTimeOffset(DateTime.SpecifyKind(reponse.Expiration, DateTimeKind.Utc));
        var proprietes = new AuthenticationProperties
        {
            IsPersistent = false,
            IssuedUtc = maintenant,
            ExpiresUtc = finJeton < maintenant + DureeSession ? finJeton : maintenant + DureeSession,
            AllowRefresh = false
        };
        proprietes.StoreTokens([new AuthenticationToken { Name = Revendications.NomJeton, Value = reponse.Jeton }]);

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identite), proprietes);
    }

    /// <summary>L'identifiant est prérempli à la prochaine connexion (30 jours).</summary>
    private void MemoriserIdentifiant(string login) =>
        Response.Cookies.Append(CookieIdentifiant, login, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/",
            Expires = horloge.GetUtcNow().AddDays(30), IsEssential = true
        });

    /// <summary>Retour à l'étape 1 ; le mot de passe et le code ne sont jamais réaffichés.</summary>
    private PageResult Refuser(string message)
    {
        Etape = 1;
        Erreur = message;
        MotDePasse = string.Empty;
        Code = null;
        ModelState.Clear();
        if (string.IsNullOrEmpty(Identifiant) && Request.Cookies.TryGetValue(CookieIdentifiant, out var memorise)) Identifiant = memorise;
        return Page();
    }

    /// <summary>Reste à l'étape 2, cases vidées.</summary>
    private PageResult RefuserCode(ConnexionsEnAttente.Attente attente, string message)
    {
        PasserAuCode(attente);
        Erreur = message;
        Code = null;
        ModelState.Clear();
        return Page();
    }

    private string RetourSur() => !string.IsNullOrEmpty(Retour) && Url.IsLocalUrl(Retour) && !Retour.StartsWith("/Connexion", StringComparison.OrdinalIgnoreCase)
        ? Retour
        : "/";
}
