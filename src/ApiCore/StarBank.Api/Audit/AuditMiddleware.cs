using Microsoft.AspNetCore.Routing;
using StarBank.Api.Securite;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Audit;

/// <summary>
/// Inscrit chaque appel à /api dans le journal d'audit, y compris les refus (401, 403, 429)
/// et les erreurs. Placé après l'authentification et avant l'autorisation.
/// L'écriture passe par un DbContext dédié : elle n'enregistre jamais par mégarde
/// les modifications en cours (et peut-être invalides) de la requête auditée.
/// </summary>
public class AuditMiddleware(RequestDelegate next, IServiceScopeFactory scopes, TimeProvider horloge, ILogger<AuditMiddleware> logger)
{
    public const string CleEmployeId = "audit.employeId";
    public const string CleLogin = "audit.login";
    public const string CleComplement = "audit.complement";

    /// <summary>Motif d'une action sensible, posé par le contrôleur (HttpContext.Items) : enregistré à part, jamais dans la ressource.</summary>
    public const string CleMotif = "audit.motif";

    /// <summary>Client concerné par l'action, posé par le contrôleur : source du journal de la fiche du client.</summary>
    public const string CleClientId = "audit.clientId";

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

            var action = Tronquer($"{ctx.Request.Method} {route}", 100);
            var libelle = Tronquer(ClassementAudit.Libelle(action), 200);
            var ressourceRetenue = Tronquer(ressource, 200);
            var adresseIp = Tronquer(ctx.Connection.RemoteIpAddress?.ToString() ?? "inconnue", 45);
            var loginAuteur = ctx.Items[CleLogin] as string ?? ctx.User.FindFirst(Revendications.Login)?.Value;

            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StarBankDbContext>();
            db.JournauxAudit.Add(new JournalAudit
            {
                // Même horloge que le reste de l'API : période du résumé, statistiques sur 24 h et export restent cohérents.
                Horodatage = horloge.GetUtcNow().UtcDateTime,
                EmployeId = employeId,
                Action = action,
                Ressource = ressourceRetenue,
                AdresseIp = adresseIp,
                Resultat = statut.ToString(),
                Libelle = libelle,
                Sensible = ClassementAudit.Sensible(action, statut.ToString()),
                Recherche = Tronquer(Texte.PourRecherche(
                    string.Join(' ', new[] { loginAuteur, action, libelle, ressourceRetenue, adresseIp }
                        .Where(v => !string.IsNullOrEmpty(v)))), 700),
                ClientId = ctx.Items[CleClientId] as Guid?,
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
