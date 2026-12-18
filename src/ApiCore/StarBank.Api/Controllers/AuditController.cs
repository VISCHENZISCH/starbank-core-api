using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Securite;
using StarBank.Application.Audit;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/audit")]
[Authorize(Policy = Politiques.Audit)]
public class AuditController(AuditService service) : ControllerBase
{
    /// <summary>
    /// Journal d'audit, du plus récent au plus ancien.
    /// Filtres facultatifs : employeId, depuis / jusqua (ISO 8601), resultat (code HTTP, ex. 403).
    /// </summary>
    [HttpGet]
    public Task<JournalAuditListeDto> Rechercher(
        [FromQuery] Guid? employeId, [FromQuery] DateTimeOffset? depuis, [FromQuery] DateTimeOffset? jusqua,
        [FromQuery] string? resultat, [FromQuery] int page = 1, [FromQuery] int taille = 50,
        CancellationToken ct = default) =>
        service.RechercherAsync(employeId, depuis, jusqua, resultat, page, taille, ct);
}
