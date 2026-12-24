using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>
/// L'API Core a refusé le jeton de l'employé connecté (401 avec « WWW-Authenticate: Bearer ») : session fermée par un
/// administrateur, sessions révoquées, compte désactivé, rôle changé ou jeton expiré. Ce n'est volontairement pas une
/// <see cref="ApiCoreException"/> : les pages qui affichent un bandeau d'erreur ne l'interceptent pas, et
/// <see cref="JetonRefuseMiddleware"/> déconnecte l'employé.
/// </summary>
public sealed class JetonRefuseException(string message) : Exception(message);

/// <summary>
/// Déconnexion propre quand l'API Core ne reconnaît plus la session : le cookie du back-office est effacé et l'employé
/// est renvoyé à la connexion avec un message (redirection ordinaire, ou en-tête HX-Redirect pour une requête htmx).
/// </summary>
public sealed class JetonRefuseMiddleware(RequestDelegate next, ILogger<JetonRefuseMiddleware> journal)
{
    public const string Motif = "session-fermee";
    public const string UrlConnexion = "/Connexion?motif=" + Motif;

    public async Task InvokeAsync(HttpContext contexte)
    {
        try
        {
            await next(contexte);
        }
        catch (JetonRefuseException) when (!contexte.Response.HasStarted)
        {
            journal.LogWarning("Jeton refusé par l'API Core pour {Login} sur {Chemin} : session fermée, révoquée ou expirée, déconnexion locale",
                contexte.User.Identity?.Name, contexte.Request.Path.Value);
            contexte.Response.Clear();
            await contexte.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            Rediriger(contexte, UrlConnexion);
        }
    }

    /// <summary>Redirection de toute la page, que la requête vienne du navigateur ou de htmx.</summary>
    public static void Rediriger(HttpContext contexte, string url, string? urlHtmx = null)
    {
        if (contexte.Request.Headers["HX-Request"] == "true")
        {
            // htmx suivrait une redirection 302 en silence et insérerait la page de connexion dans le fragment.
            contexte.Response.StatusCode = StatusCodes.Status200OK;
            contexte.Response.Headers["HX-Redirect"] = urlHtmx ?? url;
        }
        else
        {
            contexte.Response.Redirect(url);
        }
    }
}
