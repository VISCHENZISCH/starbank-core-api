using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace StarBank.BackOffice.Securite;

/// <summary>
/// Limite les tentatives de connexion par adresse IP (en plus de la limite de l'API Core) :
/// 10 envois du formulaire par minute par défaut (BackOffice:Connexion:TentativesParMinute).
/// L'affichage de la page n'est pas compté.
/// </summary>
public static class LimiteConnexion
{
    public const string Nom = "connexion";
    public const int TentativesParDefaut = 10;

    public static IServiceCollection AjouterLimiteConnexion(this IServiceCollection services, IConfiguration configuration)
    {
        var tentatives = configuration.GetValue("BackOffice:Connexion:TentativesParMinute", TentativesParDefaut);
        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(Nom, contexte => HttpMethods.IsGet(contexte.Request.Method)
                ? RateLimitPartition.GetNoLimiter("lecture")
                : RateLimitPartition.GetFixedWindowLimiter(
                    contexte.Connection.RemoteIpAddress?.ToString() ?? "inconnue",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = tentatives, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
    }
}
