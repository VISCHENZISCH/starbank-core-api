using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Common;
using StarBank.Application.Guichet;

namespace StarBank.Api.Controllers;

/// <summary>
/// Guichet : caisse du guichetier connecté, recherche de comptes et opérations d'espèces.
/// Refus métier : 422 avec l'extension « code » (CaisseFermee, CaisseDejaOuverte, CaisseCloturee,
/// AncienneCaisseOuverte, CleUtilisee,
/// CompteBloque, PieceNonConforme, SoldeInsuffisant).
/// </summary>
[ApiController]
[Route("api/guichet")]
[Authorize(Policy = Politiques.SaisieOperations)]
public class GuichetController(GuichetService service) : ControllerBase
{
    /// <summary>Caisse du guichetier connecté pour le jour demandé (aujourd'hui par défaut), avec ses opérations.</summary>
    [HttpGet("caisse")]
    public Task<CaisseDto> Caisse([FromQuery] DateOnly? jour, CancellationToken ct) =>
        service.ObtenirCaisseAsync(User.EmployeId(), jour, ct);

    [HttpPost("caisse/ouvrir")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<ActionResult<CaisseDto>> Ouvrir(OuvertureCaisseRequest req, CancellationToken ct)
    {
        if (Refuse(service.ValiderOuverture(req)) is { } probleme) return probleme;
        return await service.OuvrirAsync(User.EmployeId(), req, ct);
    }

    /// <summary>Clôture la caisse du jour, ou celle d'un jour passé oubliée (Jour), avec un motif noté dans l'audit.</summary>
    [HttpPost("caisse/cloturer")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<ActionResult<CaisseDto>> Cloturer(ClotureCaisseRequest req, CancellationToken ct)
    {
        if (Refuse(service.ValiderCloture(req)) is { } probleme) return probleme;
        if (Motif.Nettoyer(req.Motif) is { } motif) HttpContext.Items[AuditMiddleware.CleMotif] = motif;
        if (!string.IsNullOrWhiteSpace(req.Jour)) HttpContext.Items[AuditMiddleware.CleComplement] = $"caisse du {req.Jour.Trim()}";
        return await service.CloturerAsync(User.EmployeId(), req, ct);
    }

    /// <summary>Au plus 50 comptes ; q cherche dans le numéro et le nom du titulaire, sans tenir compte de la casse ni des accents.</summary>
    [HttpGet("comptes")]
    public Task<ComptesGuichetDto> Comptes([FromQuery] string? q, CancellationToken ct) =>
        service.ChercherComptesAsync(q, ct);

    [HttpGet("comptes/{numero}")]
    public Task<CompteGuichetDto> Compte(string numero, CancellationToken ct) =>
        service.ObtenirCompteAsync(numero, ct);

    /// <summary>
    /// 201 pour une nouvelle opération, 200 pour le rejeu de la même clé. Sous le seuil : exécutée (Executee) ;
    /// au-delà : en attente d'un comptable (EnAttente), sans mouvement de fonds.
    /// </summary>
    [HttpPost("operations")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<ActionResult<ResultatOperationDto>> Operation(OperationGuichetRequest req, CancellationToken ct)
    {
        if (Refuse(service.ValiderOperation(req)) is { } probleme) return probleme;
        if (Motif.Nettoyer(req.Motif) is { } motif) HttpContext.Items[AuditMiddleware.CleMotif] = motif;

        var (resultat, creee) = await service.OperationAsync(User.EmployeId(), req, ct);
        return creee ? StatusCode(StatusCodes.Status201Created, resultat) : Ok(resultat);
    }

    private ActionResult? Refuse(IReadOnlyList<(string Champ, string Message)> erreurs)
    {
        if (erreurs.Count == 0) return null;
        foreach (var (champ, message) in erreurs) ModelState.AddModelError(champ, message);
        return ValidationProblem();
    }
}
