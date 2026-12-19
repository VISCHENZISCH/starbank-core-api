using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StarBank.Application.Abstractions;
using StarBank.Application.Auth;
using StarBank.Application.Sessions;

namespace StarBank.Api.Securite;

public static class AuthentificationExtensions
{
    public const string LimiteConnexion = "connexion";

    /// <summary>Quota anti force brute : tentatives par fenêtre et par adresse IP.</summary>
    public const int QuotaTentatives = 10;
    public const int QuotaFenetreSecondes = 60;

    public static IServiceCollection AddAuthentificationEmployes(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.Section))
            .ValidateDataAnnotations()
            .Validate(o => JwtOptions.CleValide(o.Cle), "Jwt:Cle doit être une clé base64 d'au moins 32 octets.")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IJetonService, JetonService>();
        services.AddSingleton<IDefiService, DefiService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                var o = jwt.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = o.Emetteur,
                    ValidAudience = o.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(o.CleOctets()),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = Revendications.Login,
                    RoleClaimType = Revendications.Role,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                bearer.Events = new JwtBearerEvents { OnTokenValidated = VerifierEmployeAsync };
            });

        services.AddAuthorization(Politiques.Configurer);
        services.AddSingleton<IAuthorizationHandler, MotDePasseAJourHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, MotDePasseProvisoireResultHandler>();

        // Anti force brute : 10 tentatives par minute et par adresse IP (connexion, second facteur, vérification et changement de mot de passe).
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LimiteConnexion, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "inconnue",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = QuotaTentatives,
                    Window = TimeSpan.FromSeconds(QuotaFenetreSecondes),
                    QueueLimit = 0
                }));
        });

        return services;
    }

    /// <summary>
    /// À chaque requête : l'employé doit toujours exister, être actif et avoir le même rôle
    /// que dans son jeton. Désactiver un employé ou changer son rôle coupe donc l'accès immédiatement.
    /// </summary>
    private static async Task VerifierEmployeAsync(TokenValidatedContext ctx)
    {
        var sub = ctx.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var role = ctx.Principal?.FindFirst(Revendications.Role)?.Value;
        if (!Guid.TryParse(sub, out var id))
        {
            ctx.Fail("Jeton sans identifiant d'employé.");
            return;
        }

        var db = ctx.HttpContext.RequestServices.GetRequiredService<IStarBankDbContext>();
        var employe = await db.Employes.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new { e.Actif, e.Role, e.DoitChangerMotDePasse, e.VersionJeton })
            .FirstOrDefaultAsync(ctx.HttpContext.RequestAborted);

        if (employe is null || !employe.Actif || employe.Role.ToString() != role)
        {
            ctx.Fail("Employé inactif, supprimé ou rôle modifié.");
            return;
        }

        // Jetons émis avant une révocation de sessions (claim absente = jeton antérieur à la fonctionnalité = version 0).
        var version = int.TryParse(ctx.Principal?.FindFirst(Revendications.VersionJeton)?.Value, out var v) ? v : 0;
        if (version != employe.VersionJeton)
        {
            ctx.Fail("Session révoquée.");
            return;
        }

        // Session ouverte : un jeton sans sid, d'une session inconnue, fermée ou expirée est refusé.
        var sid = ctx.Principal?.SessionId();
        var sessions = ctx.HttpContext.RequestServices.GetRequiredService<SessionService>();
        if (sid is null || !await sessions.ValiderEtTracerAsync(sid.Value, id, ctx.HttpContext.RequestAborted))
        {
            ctx.Fail("Session fermée, expirée ou inconnue.");
            return;
        }

        // Lu en base, pas dans le jeton : dès que le mot de passe est changé, le même jeton redonne tous les droits.
        if (employe.DoitChangerMotDePasse)
            ctx.Principal!.AddIdentity(new ClaimsIdentity([new Claim(Revendications.MotDePasseProvisoire, "true")]));
    }
}
