using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace StarBank.Portail.Bff;

public static class Protections
{
    public const string LimiteEssais = "essais";

    public const string LimiteDemandes = "demandes";

    /// <summary>
    /// En-tête exigé sur toute écriture. Un autre site ne peut pas l'ajouter sans l'accord du portail, qui ne l'accorde
    /// à personne : avec le cookie SameSite=Strict, cela bloque les requêtes forgées.
    /// </summary>
    public const string EnTete = "X-StarBank-Portail";

    public static IServiceCollection AjouterLimites(this IServiceCollection services) => services.AddRateLimiter(o =>
    {
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        o.OnRejected = async (c, ct) => await Reponses.TropDEssais().ExecuteAsync(c.HttpContext);
        o.AddPolicy(LimiteEssais, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "inconnue",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = http.RequestServices.GetRequiredService<IOptions<PortailOptions>>().Value.EssaisParMinute,
                Window = TimeSpan.FromMinutes(1)
            }));
        // Bien plus serré : des demandes en masse arrêteraient le relevé de l'API pour tout le monde.
        o.AddPolicy(LimiteDemandes, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "inconnue",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = http.RequestServices.GetRequiredService<IOptions<PortailOptions>>().Value.DemandesParHeure,
                Window = TimeSpan.FromHours(1)
            }));
    });

    public static IApplicationBuilder UseProtections(this IApplicationBuilder app) => app.Use(async (http, suivant) =>
    {
        var h = http.Response.Headers;
        h.CacheControl = "no-store";
        h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "no-referrer";

        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method) && !http.Request.Headers.ContainsKey(EnTete))
        {
            await Reponses.OrigineRefusee().ExecuteAsync(http);
            return;
        }
        await suivant();
    });
}
