using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Auth;
using StarBank.Application.Employes;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth, EmployeService employes) : ControllerBase
{
    /// <summary>Échange login + mot de passe contre un jeton Bearer.</summary>
    [HttpPost("connexion")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthentificationExtensions.LimiteConnexion)]
    [Consumes("application/xml")]
    public async Task<AuthentificationDto> Connexion(ConnexionRequest req, CancellationToken ct)
    {
        // Pour le journal d'audit : login tenté (succès ou échec) et employé reconnu.
        HttpContext.Items[AuditMiddleware.CleLogin] = req.Login;
        var resultat = await auth.ConnecterAsync(req, ct);
        HttpContext.Items[AuditMiddleware.CleEmployeId] = resultat.Employe.Id;
        return resultat;
    }

    /// <summary>L'employé connecté.</summary>
    [HttpGet("moi")]
    [Authorize(Policy = Politiques.MotDePasseProvisoireAccepte)]
    public Task<EmployeDto> Moi(CancellationToken ct) => employes.ObtenirAsync(User.EmployeId(), ct);

    [HttpPost("mot-de-passe")]
    [Authorize(Policy = Politiques.MotDePasseProvisoireAccepte)]
    [EnableRateLimiting(AuthentificationExtensions.LimiteConnexion)]
    [Consumes("application/xml")]
    public async Task<IActionResult> ChangerMotDePasse(ChangerMotDePasseRequest req, CancellationToken ct)
    {
        await auth.ChangerMotDePasseAsync(User.EmployeId(), req, ct);
        return NoContent();
    }
}
