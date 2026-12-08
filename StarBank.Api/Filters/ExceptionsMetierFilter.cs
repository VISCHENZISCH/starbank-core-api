using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using StarBank.Application.Common;
using StarBank.Domain.Exceptions;

namespace StarBank.Api.Filters;

/// <summary>
/// Traduit les exceptions métier en ProblemDetails (RFC 9457), sérialisés en XML
/// par le formateur de l'API.
/// </summary>
public class ExceptionsMetierFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        (int status, string titre)? mapping = context.Exception switch
        {
            IdentifiantsInvalidesException => (StatusCodes.Status401Unauthorized, "Authentification refusée"),
            AccesRefuseException => (StatusCodes.Status403Forbidden, "Accès refusé"),
            NotFoundException => (StatusCodes.Status404NotFound, "Ressource introuvable"),
            DomainException => (StatusCodes.Status422UnprocessableEntity, "Règle métier non respectée"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Conflit de mise à jour"),
            _ => null
        };
        if (mapping is not { } m) return; // laissé au gestionnaire global (500)

        var detail = context.Exception is DbUpdateConcurrencyException
            ? "La ressource a été modifiée par une autre opération. Réessayez."
            : context.Exception.Message;

        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = m.status,
            Title = m.titre,
            Detail = detail,
            Instance = context.HttpContext.Request.Path
        })
        { StatusCode = m.status };
        context.ExceptionHandled = true;
    }
}
