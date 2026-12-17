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
/// </summary>
[EnableRateLimiting(LimiteConnexion.Nom)]
public class ConnexionModel(
    IAuthApi auth,
    ISecondFacteurApi secondFacteur,
    ConnexionsEnAttente enAttente,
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
    public const string MessageProvisoire = "Votre mot de passe est provisoire : il doit être changé avant d'accéder au back-office. Contactez l'administrateur sécurité.";
    public const string MessageHorsReseau = "Connexion impossible depuis ce poste : accès réservé au réseau interne de l'agence.";

    [BindProperty, Required, StringLength(50)]
    public string Identifiant { get; set; } = string.Empty;

    [BindProperty, Required, StringLength(128), DataType(DataType.Password)]
    public string MotDePasse { get; set; } = string.Empty;

    /// <summary>Code de l'application d'authentification (espaces tolérés : « 470 213 »).</summary>
    [BindProperty]
    public string? Code { get; set; }

    [BindProperty]
    public bool SeSouvenir { get; set; } = true;

    [BindProperty(SupportsGet = true, Name = "retour")]
    public string? Retour { get; set; }

    /// <summary>1 : identifiant et mot de passe ; 2 : code.</summary>
    public int Etape { get; private set; } = 1;

    /// <summary>Identifiant rappelé à l'étape 2.</summary>
    public string? LoginEnAttente { get; private set; }

    public string? Erreur { get; private set; }
    public ReseauInterne.Poste Poste { get; private set; } = new("poste inconnu", "—", false);

    /// <summary>Le code sans espaces ; null s'il ne compte pas exactement six chiffres.</summary>
    public static string? CodeSaisi(string? saisie)
    {
        var code = string.Concat((saisie ?? string.Empty).Where(c => c != ' '));
        return code.Length == 6 && code.All(char.IsAsciiDigit) ? code : null;
    }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(RetourSur());
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        var attente = AttenteCourante();
        if (attente is not null) PasserAuCode(attente);
        else if (Request.Cookies.TryGetValue(CookieIdentifiant, out var memorise)) Identifiant = memorise;
        return Page();
    }

    /// <summary>Étape 1 : identifiant et mot de passe.</summary>
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        AbandonnerAttente();
        if (HorsReseau()) return Refuser(MessageHorsReseau);

        if (!ModelState.IsValid)
        {
            journal.LogInformation("Connexion refusée (saisie incomplète) depuis {AdresseIp}", Poste.Adresse);
            return Refuser(MessageRefus);
        }

        Authentification? reponse;
        try
        {
            reponse = await auth.ConnexionAsync(Identifiant.Trim(), MotDePasse, ct);
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "API Core indisponible pendant la connexion de {Login} ({Statut})", Identifiant, e.CodeAffiche);
            return Refuser(e.Statut == System.Net.HttpStatusCode.TooManyRequests ? MessageRefus : MessageIndisponible);
        }

        if (reponse is null)
        {
            journal.LogWarning("Échec de connexion pour {Login} depuis {AdresseIp} (identifiants)", Identifiant, Poste.Adresse);
            return Refuser(MessageRefus);
        }

        var id = enAttente.Ouvrir(reponse, Poste.Adresse, SeSouvenir);
        Response.Cookies.Append(ConnexionsEnAttente.Cookie, id, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true,
            MaxAge = ConnexionsEnAttente.Duree
        });
        journal.LogInformation("Mot de passe accepté pour {Login} depuis {AdresseIp} : code demandé", reponse.Employe.Login, Poste.Adresse);
        // Redirection : un rechargement de la page ne renvoie jamais le mot de passe.
        return RedirectToPage(new { retour = Retour });
    }

    /// <summary>Étape 2 : code de l'application d'authentification.</summary>
    public async Task<IActionResult> OnPostCodeAsync(CancellationToken ct)
    {
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        if (HorsReseau()) { AbandonnerAttente(); return Refuser(MessageHorsReseau); }

        var attente = AttenteCourante();
        if (attente is null) { AbandonnerAttente(); return Refuser(MessageExpire); }

        var reponse = attente.Reponse;
        var code = CodeSaisi(Code);
        bool valide;
        try
        {
            valide = code is not null && await secondFacteur.VerifierCodeAsync(reponse.Employe.Id, code, ct);
        }
        catch (ApiCoreException e)
        {
            journal.LogError(e, "API Core indisponible pendant la vérification du code de {Login} ({Statut})", reponse.Employe.Login, e.CodeAffiche);
            return RefuserCode(attente, MessageIndisponible);
        }

        if (!valide)
        {
            journal.LogWarning("Code refusé pour {Login} depuis {AdresseIp}", reponse.Employe.Login, Poste.Adresse);
            if (attente.CompterEchec()) return RefuserCode(attente, MessageCodeRefuse);
            journal.LogWarning("Connexion de {Login} annulée : trop de codes incorrects", reponse.Employe.Login);
            AbandonnerAttente();
            return Refuser(MessageTropDEssais);
        }

        AbandonnerAttente();
        if (reponse.Employe.DoitChangerMotDePasse)
        {
            journal.LogInformation("Connexion de {Login} bloquée : mot de passe provisoire", reponse.Employe.Login);
            return Refuser(MessageProvisoire);
        }

        SeSouvenir = attente.SeSouvenir;
        await OuvrirSessionAsync(reponse);
        MemoriserIdentifiant(reponse.Employe.Login);
        journal.LogInformation("Connexion de {Login} ({Role}) depuis {Poste} {AdresseIp}",
            reponse.Employe.Login, reponse.Employe.Role, Poste.Nom, Poste.Adresse);
        return LocalRedirect(RetourSur());
    }

    /// <summary>« Changer » : retour à l'étape 1.</summary>
    public IActionResult OnPostAnnuler()
    {
        AbandonnerAttente();
        return RedirectToPage(new { retour = Retour });
    }

    private bool HorsReseau()
    {
        if (!postes.Value.ExigerReseauInterne || Poste.Interne) return false;
        journal.LogWarning("Connexion refusée hors réseau interne depuis {AdresseIp}", Poste.Adresse);
        return true;
    }

    private ConnexionsEnAttente.Attente? AttenteCourante() =>
        enAttente.Lire(Request.Cookies[ConnexionsEnAttente.Cookie], Poste.Adresse);

    private void AbandonnerAttente()
    {
        if (!Request.Cookies.TryGetValue(ConnexionsEnAttente.Cookie, out var id)) return;
        enAttente.Fermer(id);
        Response.Cookies.Delete(ConnexionsEnAttente.Cookie, new CookieOptions { Secure = true, Path = "/" });
    }

    private void PasserAuCode(ConnexionsEnAttente.Attente attente)
    {
        Etape = 2;
        LoginEnAttente = attente.Reponse.Employe.Login;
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

    private void MemoriserIdentifiant(string login)
    {
        if (SeSouvenir)
            Response.Cookies.Append(CookieIdentifiant, login, new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/",
                Expires = horloge.GetUtcNow().AddDays(30), IsEssential = true
            });
        else
            Response.Cookies.Delete(CookieIdentifiant, new CookieOptions { Secure = true, Path = "/" });
    }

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
