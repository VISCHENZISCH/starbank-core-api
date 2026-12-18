using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace StarBank.Api.Securite;

/// <summary>Exigence : l'employé n'a pas de mot de passe provisoire en attente de changement.</summary>
public sealed class MotDePasseAJourRequirement : IAuthorizationRequirement;

public sealed class MotDePasseAJourHandler : AuthorizationHandler<MotDePasseAJourRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MotDePasseAJourRequirement requirement)
    {
        if (!context.User.HasClaim(c => c.Type == Revendications.MotDePasseProvisoire))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Quand le refus vient d'un mot de passe provisoire, renvoie un 403 explicite
/// (ProblemDetails) au lieu d'un 403 vide.
/// </summary>
public sealed class MotDePasseProvisoireResultHandler(IProblemDetailsService problemDetails) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _parDefaut = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Forbidden &&
            result.AuthorizationFailure?.FailedRequirements.OfType<MotDePasseAJourRequirement>().Any() == true)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await problemDetails.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails =
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Changement de mot de passe requis",
                    Detail = "Votre mot de passe a été réinitialisé. Choisissez-en un nouveau via POST /api/auth/mot-de-passe avant toute autre opération.",
                    Instance = context.Request.Path
                }
            });
            return;
        }
        await _parDefaut.HandleAsync(next, context, policy, result);
    }
}
