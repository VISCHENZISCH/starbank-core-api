using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Controle;

namespace StarBank.Api.Controllers;

/// <summary>Contrôle interne de la comptabilité.</summary>
[ApiController]
[Route("api/controle")]
[Authorize(Policy = Politiques.ValidationOperations)]
public class ControleController(ControleService service) : ControllerBase
{
    /// <summary>Tous les soldes recalculés à l'instant, écarts de caisse et caisses jamais clôturées.</summary>
    [HttpGet]
    public Task<ControleInterneDto> Lire(CancellationToken ct) => service.LireAsync(ct);

    /// <summary>Nombre de points à contrôler, sans recalcul des soldes.</summary>
    [HttpGet("nombre")]
    public Task<PointsAControlerDto> Compter(CancellationToken ct) => service.CompterAsync(ct);

    /// <summary>
    /// Explique un écart de caisse : motif obligatoire (20 à 500 caractères). 422 QuatreYeux pour sa propre caisse ou une caisse qu'on a comptée ;
    /// 422 SansEcart si la caisse n'a pas ou plus d'écart à expliquer.
    /// </summary>
    [HttpPost("caisses/{id:guid}/explication")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<IActionResult> Expliquer(Guid id, ExpliquerEcartRequest req, CancellationToken ct)
    {
        var motif = req.Motif.Trim();
        HttpContext.Items[AuditMiddleware.CleMotif] = motif;
        await service.ExpliquerAsync(id, User.EmployeId(), motif, ct);
        return NoContent();
    }

    /// <summary>
    /// Clôture la caisse d'un guichetier absent, pour un jour passé : espèces comptées et motif obligatoires.
    /// 422 QuatreYeux pour sa propre caisse, CaisseDuJour pour celle d'aujourd'hui, CaisseCloturee si c'est déjà fait.
    /// </summary>
    [HttpPost("caisses/{id:guid}/cloture")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<IActionResult> Cloturer(Guid id, CloturerPourAbsentRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        await service.CloturerPourAbsentAsync(id, User.EmployeId(), req.EspecesComptees!.Value, ct);
        return NoContent();
    }
}
