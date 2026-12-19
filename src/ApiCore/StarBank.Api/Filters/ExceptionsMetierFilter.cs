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
            DoublonException => (StatusCodes.Status409Conflict, "Doublon"),
            ConflitMetierException => (StatusCodes.Status409Conflict, "Action sans effet ou conflit"),
            DomainException => (StatusCodes.Status422UnprocessableEntity, "Règle métier non respectée"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Conflit de mise à jour"),
            _ => null
        };
        if (mapping is not { } m) return; // laissé au gestionnaire global (500)

        var detail = context.Exception is DbUpdateConcurrencyException
            ? "La ressource a été modifiée par une autre opération. Réessayez."
            : context.Exception.Message;

        var probleme = new ProblemDetails
        {
            Status = m.status,
            Title = m.titre,
            Detail = detail,
            Instance = context.HttpContext.Request.Path
        };
        if (context.Exception is DoublonException doublon)
            probleme.Extensions["champ"] = doublon.Champ; // Matricule ou Login : le client sait quel champ signaler
        if (context.Exception is ConflitMetierException conflit)
        {
            probleme.Extensions["code"] = conflit.Code; // 409 distinguable : AccesDejaGele, DemandeDejaTraitee, Doublon…
            foreach (var (cle, valeur) in conflit.Extensions) probleme.Extensions[cle] = valeur;
        }
        if (context.Exception is DomainException { Code: { } code })
            probleme.Extensions["code"] = code; // refus métier distinguable sans lire le message

        context.Result = new ObjectResult(probleme) { StatusCode = m.status };
        context.ExceptionHandled = true;
    }
}
