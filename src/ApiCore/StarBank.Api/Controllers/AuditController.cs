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
    /// Filtres facultatifs : employeId, depuis / jusqua (ISO 8601), resultat (code HTTP, ex. 403),
    /// q (texte cherché dans le login, l'action, le libellé, la ressource et l'adresse IP, sans tenir compte des accents ni de la casse),
    /// sensible=true, famille=refus (résultats 4xx et 5xx). Page de 500 entrées au plus.
    /// La réponse porte aussi un Resume de la période seule (depuis / jusqua).
    /// </summary>
    [HttpGet]
    public Task<JournalAuditListeDto> Rechercher(
        [FromQuery] Guid? employeId, [FromQuery] DateTimeOffset? depuis, [FromQuery] DateTimeOffset? jusqua,
        [FromQuery] string? resultat, [FromQuery] string? q, [FromQuery] bool? sensible, [FromQuery] string? famille,
        [FromQuery] int page = 1, [FromQuery] int taille = 50, CancellationToken ct = default) =>
        service.RechercherAsync(employeId, depuis, jusqua, resultat, q, sensible, famille, page, taille, ct);
}
