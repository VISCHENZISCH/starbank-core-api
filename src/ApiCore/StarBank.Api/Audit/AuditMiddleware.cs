using Microsoft.AspNetCore.Routing;
using StarBank.Api.Securite;
using StarBank.Domain.Entities;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Audit;

/// <summary>
/// Inscrit chaque appel à /api dans le journal d'audit, y compris les refus (401, 403, 429)
/// et les erreurs. Placé après l'authentification et avant l'autorisation.
/// L'écriture passe par un DbContext dédié : elle n'enregistre jamais par mégarde
/// les modifications en cours (et peut-être invalides) de la requête auditée.
/// </summary>
public class AuditMiddleware(RequestDelegate next, IServiceScopeFactory scopes, ILogger<AuditMiddleware> logger)
{
    public const string CleEmployeId = "audit.employeId";
    public const string CleLogin = "audit.login";
    public const string CleComplement = "audit.complement";

    /// <summary>Motif d'une action sensible, posé par le contrôleur (HttpContext.Items) : enregistré à part, jamais dans la ressource.</summary>
    public const string CleMotif = "audit.motif";

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (!ctx.Request.Path.StartsWithSegments("/api"))
        {
            await next(ctx);
            return;
        }

        var statut = StatusCodes.Status500InternalServerError;
        try
        {
            await next(ctx);
            statut = ctx.Response.StatusCode;
        }
        finally
        {
            await EnregistrerAsync(ctx, statut);
        }
    }

    private async Task EnregistrerAsync(HttpContext ctx, int statut)
    {
        try
        {
            Guid? employeId = ctx.User.Identity?.IsAuthenticated == true ? ctx.User.EmployeId() : null;
            employeId ??= ctx.Items[CleEmployeId] as Guid?;

            var route = (ctx.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? ctx.Request.Path.Value ?? "";
            var ressource = ctx.Request.Path.Value ?? "";
            if (ctx.Items[CleLogin] is string login)
                ressource += $" (login={login})";
            if (ctx.Items[CleComplement] is string complement)
                ressource += $" ({complement})";

            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StarBankDbContext>();
            db.JournauxAudit.Add(new JournalAudit
            {
                EmployeId = employeId,
                Action = Tronquer($"{ctx.Request.Method} {route}", 100),
                Ressource = Tronquer(ressource, 200),
                AdresseIp = Tronquer(ctx.Connection.RemoteIpAddress?.ToString() ?? "inconnue", 45),
                Resultat = statut.ToString(),
                Motif = ctx.Items[CleMotif] is string motif ? Tronquer(motif, 500) : null
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // La réponse est déjà partie : on ne peut que signaler l'échec d'écriture.
            logger.LogError(ex, "Échec d'écriture du journal d'audit pour {Methode} {Chemin}",
                ctx.Request.Method, ctx.Request.Path);
        }
    }

    private static string Tronquer(string valeur, int max) => valeur.Length <= max ? valeur : valeur[..max];
}
