using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Audit;

/// <summary>
/// Inscrit chaque appel à /api dans le journal d'audit, y compris les refus (401, 403, 429)
/// et les erreurs. Placé après l'authentification et avant l'autorisation.
/// Une action réussie qui modifie des données est déjà notée avec elle (<see cref="AuditTransactionnelAttribute"/>).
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

    /// <summary>Posé quand la ligne a été enregistrée avec l'action (<see cref="AuditTransactionnelAttribute"/>) : ne pas la noter deux fois.</summary>
    internal const string CleDejaNote = "audit.dejaNote";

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
            if (!ctx.Items.ContainsKey(CleDejaNote)) await EnregistrerAsync(ctx, statut);
        }
    }

    private async Task EnregistrerAsync(HttpContext ctx, int statut)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StarBankDbContext>();
            // Même horloge que le reste de l'API : période du résumé, statistiques sur 24 h et export restent cohérents.
            db.JournauxAudit.Add(LigneAudit.Creer(ctx, statut, horloge.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // La réponse est déjà partie : on ne peut que signaler l'échec d'écriture.
            logger.LogError(ex, "Échec d'écriture du journal d'audit pour {Methode} {Chemin}",
                ctx.Request.Method, ctx.Request.Path);
        }
    }
}
