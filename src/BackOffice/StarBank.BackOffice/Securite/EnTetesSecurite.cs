namespace StarBank.BackOffice.Securite;

/// <summary>
/// En-têtes de sécurité de chaque réponse. La CSP n'autorise que les ressources du back-office :
/// aucun script ni style inline, aucune ressource externe (polices et htmx sont servis localement).
/// HSTS est ajouté par UseHsts hors développement.
/// </summary>
public static class EnTetesSecurite
{
    public const string Csp =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'";

    public static IApplicationBuilder UseEnTetesSecurite(this IApplicationBuilder app) =>
        app.Use(async (contexte, suivant) =>
        {
            var h = contexte.Response.Headers;
            h.ContentSecurityPolicy = Csp;
            h.XContentTypeOptions = "nosniff";
            h.XFrameOptions = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            h["Cross-Origin-Opener-Policy"] = "same-origin";
            await suivant();
        });
}
