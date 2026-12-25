using System.Data;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using StarBank.Application.Abstractions;

namespace StarBank.Api.Audit;

/// <summary>
/// À poser sur chaque action qui modifie des données : l'action et sa ligne d'audit sont enregistrées dans la même
/// transaction. Si l'une échoue, l'autre est annulée. Un refus annule la transaction et reste noté par
/// <see cref="AuditMiddleware"/>, comme les lectures.
/// À ne pas poser sur l'authentification : un mot de passe faux enregistre le compteur d'échecs puis refuse,
/// et l'annulation effacerait ce compteur.
/// Un e-mail envoyé par l'action part avant la validation : un échec d'envoi non rattrapé annule donc aussi l'action.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AuditTransactionnelAttribute(IsolationLevel isolation = IsolationLevel.ReadCommitted) : Attribute, IAsyncActionFilter
{
    /// <summary>« Serializable » quand la règle vérifiée porte sur d'autres lignes que celle qui est modifiée.</summary>
    public IsolationLevel Isolation { get; } = isolation;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        await using var transaction = await services.GetRequiredService<IOuvreurTransaction>().OuvrirAsync(Isolation, http.RequestAborted);

        var execution = await next();

        // Exception ou réponse d'erreur : la transaction est jetée sans être validée.
        if (execution.Canceled || (execution.Exception is not null && !execution.ExceptionHandled)) return;
        var statut = (execution.Result as IStatusCodeActionResult)?.StatusCode ?? StatusCodes.Status200OK;
        if (statut >= StatusCodes.Status400BadRequest) return;

        // Le résultat n'est pas encore envoyé : un échec ici devient une réponse d'erreur, jamais un faux succès.
        var db = services.GetRequiredService<IStarBankDbContext>();
        db.JournauxAudit.Add(LigneAudit.Creer(http, statut, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
        http.Items[AuditMiddleware.CleDejaNote] = true;
    }
}
