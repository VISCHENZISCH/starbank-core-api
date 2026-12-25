using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Auth;
using StarBank.Application.Employes;
using StarBank.Application.Sessions;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth, EmployeService employes, SessionService sessions) : ControllerBase
{
    /// <summary>
    /// Première étape : login + mot de passe. Renvoie un défi (5 minutes) à relever par le code à 6 chiffres,
    /// avec le secret à enrôler la première fois. Aucun jeton d'accès à ce stade.
    /// </summary>
    [HttpPost("connexion")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthentificationExtensions.LimiteConnexion)]
    [Consumes("application/xml")]
    public async Task<DefiDto> Connexion(ConnexionRequest req, CancellationToken ct)
    {
        // Pour le journal d'audit : login tenté (succès ou échec) et employé reconnu.
        HttpContext.Items[AuditMiddleware.CleLogin] = req.Login;
        var resultat = await auth.ConnecterAsync(req, ct);
        HttpContext.Items[AuditMiddleware.CleEmployeId] = resultat.Employe.Id;
        return resultat;
    }

    /// <summary>Seconde étape : défi + code à 6 chiffres contre le jeton Bearer complet.</summary>
    [HttpPost("second-facteur")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthentificationExtensions.LimiteConnexion)]
    [Consumes("application/xml")]
    public Task<AuthentificationDto> SecondFacteur(SecondFacteurRequest req, CancellationToken ct) =>
        auth.ValiderSecondFacteurAsync(req, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "inconnue", (login, id) =>
        {
            HttpContext.Items[AuditMiddleware.CleLogin] = login;
            HttpContext.Items[AuditMiddleware.CleEmployeId] = id;
        }, ct);

    /// <summary>Déconnexion : ferme la session du jeton présenté, qui ne sert plus à rien.</summary>
    [HttpPost("deconnexion")]
    [Authorize(Policy = Politiques.MotDePasseProvisoireAccepte)]
    public async Task<IActionResult> Deconnexion(CancellationToken ct)
    {
        if (User.SessionId() is { } sid) await sessions.DeconnecterAsync(sid, ct);
        return NoContent();
    }

    /// <summary>Vérifie le mot de passe de l'employé connecté (re-saisie avant une action critique). Toujours 200 : valide ou non.</summary>
    [HttpPost("verification")]
    [Authorize(Policy = Politiques.MotDePasseProvisoireAccepte)]
    [EnableRateLimiting(AuthentificationExtensions.LimiteConnexion)]
    [Consumes("application/xml")]
    public Task<ResultatVerificationDto> Verification(VerificationRequest req, CancellationToken ct) =>
        auth.VerifierMotDePasseAsync(User.EmployeId(), req, ct);

    /// <summary>L'employé connecté.</summary>
    [HttpGet("moi")]
    [Authorize(Policy = Politiques.MotDePasseProvisoireAccepte)]
    public Task<EmployeDto> Moi(CancellationToken ct) => employes.ObtenirAsync(User.EmployeId(), ct);

    /// <summary>
    /// Mot de passe choisi avec le lien reçu par e-mail. Sans jeton d'accès : le lien, à usage unique, tient lieu de preuve.
    /// N'ouvre pas de session. Lien expiré, déjà utilisé ou inconnu : 422 LienInvalide.
    /// </summary>
    [HttpPost("choix-mot-de-passe")]
    [AllowAnonymous]
    [AuditTransactionnel]
    [EnableRateLimiting(AuthentificationExtensions.LimiteConnexion)]
    [Consumes("application/xml")]
    public async Task<IActionResult> ChoisirMotDePasse(ChoisirMotDePasseRequest req, CancellationToken ct)
    {
        await auth.ChoisirMotDePasseAsync(req, (login, id) =>
        {
            HttpContext.Items[AuditMiddleware.CleLogin] = login;
            HttpContext.Items[AuditMiddleware.CleEmployeId] = id;
        }, ct);
        return NoContent();
    }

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
