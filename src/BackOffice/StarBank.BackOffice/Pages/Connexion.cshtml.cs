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

/// <summary>Connexion employé (Main.dc.html) : identifiant, mot de passe, code à 6 chiffres.</summary>
[EnableRateLimiting(LimiteConnexion.Nom)]
public class ConnexionModel(
    IAuthApi auth,
    ISecondFacteurApi secondFacteur,
    ReseauInterne reseau,
    IOptions<PosteOptions> postes,
    TimeProvider horloge,
    ILogger<ConnexionModel> journal) : PageModel
{
    public const string CookieIdentifiant = "__Host-starbank-id";
    public static readonly TimeSpan DureeSession = TimeSpan.FromHours(8);

    /// <summary>Un seul message, quel que soit le champ faux (Main.dc.html, encadré d'aide).</summary>
    public const string MessageRefus = "Connexion refusée : identifiant, mot de passe ou code incorrect.";
    public const string MessageIndisponible = "Le service de connexion ne répond pas. Réessayez dans un instant.";
    public const string MessageProvisoire = "Votre mot de passe est provisoire : il doit être changé avant d'accéder au back-office. Contactez l'administrateur sécurité.";
    public const string MessageHorsReseau = "Connexion impossible depuis ce poste : accès réservé au réseau interne de l'agence.";

    [BindProperty, Required, StringLength(50)]
    public string Identifiant { get; set; } = string.Empty;

    [BindProperty, Required, StringLength(128), DataType(DataType.Password)]
    public string MotDePasse { get; set; } = string.Empty;

    /// <summary>Les six cases du code, dans l'ordre.</summary>
    [BindProperty]
    public string?[] Chiffres { get; set; } = new string?[6];

    [BindProperty]
    public bool SeSouvenir { get; set; } = true;

    [BindProperty(SupportsGet = true, Name = "retour")]
    public string? Retour { get; set; }

    public string? Erreur { get; private set; }
    public ReseauInterne.Poste Poste { get; private set; } = new("poste inconnu", "—", false);

    /// <summary>Concatène les six cases ; null si le code n'est pas exactement six chiffres.</summary>
    public static string? CodeSaisi(IReadOnlyList<string?> chiffres)
    {
        if (chiffres.Count != 6) return null;
        var cases = chiffres.Select(c => c?.Trim() ?? string.Empty).ToList();
        return cases.All(c => c.Length == 1 && char.IsAsciiDigit(c[0])) ? string.Concat(cases) : null;
    }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(RetourSur());
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        if (Request.Cookies.TryGetValue(CookieIdentifiant, out var memorise)) Identifiant = memorise;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        Poste = reseau.Identifier(HttpContext.Connection.RemoteIpAddress);
        var code = CodeSaisi(Chiffres);

        if (postes.Value.ExigerReseauInterne && !Poste.Interne)
        {
            journal.LogWarning("Connexion refusée hors réseau interne depuis {AdresseIp} pour {Login}", Poste.Adresse, Identifiant);
            return Refuser(MessageHorsReseau);
        }
        if (!ModelState.IsValid || code is null)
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

        if (reponse is null || !await secondFacteur.VerifierCodeAsync(reponse.Employe.Id, code, ct))
        {
            journal.LogWarning("Échec de connexion pour {Login} depuis {AdresseIp} ({Etape})",
                Identifiant, Poste.Adresse, reponse is null ? "identifiants" : "second facteur");
            return Refuser(MessageRefus);
        }

        if (reponse.Employe.DoitChangerMotDePasse)
        {
            journal.LogInformation("Connexion de {Login} bloquée : mot de passe provisoire", reponse.Employe.Login);
            return Refuser(MessageProvisoire);
        }

        await OuvrirSessionAsync(reponse);
        MemoriserIdentifiant(reponse.Employe.Login);
        journal.LogInformation("Connexion de {Login} ({Role}) depuis {Poste} {AdresseIp}",
            reponse.Employe.Login, reponse.Employe.Role, Poste.Nom, Poste.Adresse);
        return LocalRedirect(RetourSur());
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

    private PageResult Refuser(string message)
    {
        Erreur = message;
        MotDePasse = string.Empty;
        Chiffres = new string?[6];
        ModelState.Clear(); // le mot de passe et le code ne sont jamais réaffichés
        return Page();
    }

    private string RetourSur() => !string.IsNullOrEmpty(Retour) && Url.IsLocalUrl(Retour) && !Retour.StartsWith("/Connexion", StringComparison.OrdinalIgnoreCase)
        ? Retour
        : "/";
}
