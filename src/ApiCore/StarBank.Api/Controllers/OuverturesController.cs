using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Conseil;
using StarBank.Application.Ouvertures;

namespace StarBank.Api.Controllers;

/// <summary>
/// Demandes d'ouverture de compte venues du site public, communes à tous les conseillers. Pour accepter une demande : créer le
/// client avec POST api/clients et l'élément DemandeId. 409 DemandeDejaTraitee si un autre conseiller l'a déjà traitée.
/// </summary>
[ApiController]
[Route("api/ouvertures")]
[Authorize(Policy = Politiques.GestionClientele)]
public class OuverturesController(OuvertureService service) : ControllerBase
{
    /// <summary>Demandes en attente, les plus anciennes d'abord (200 au plus).</summary>
    [HttpGet]
    public Task<DemandesOuvertureDto> Lister(CancellationToken ct) => service.ListerAsync(ct);

    /// <summary>Pastille du menu.</summary>
    [HttpGet("nombre")]
    public async Task<NombreOuverturesDto> Compter(CancellationToken ct) => new() { Nombre = await service.CompterAsync(ct) };

    /// <summary>Une demande en attente ; 404 si elle est inconnue ou déjà traitée.</summary>
    [HttpGet("{id:guid}")]
    public Task<DemandeOuvertureDto> Obtenir(Guid id, CancellationToken ct) => service.LireAsync(id, ct);

    /// <summary>Refuse la demande (motif de 20 à 500 caractères) : 204. Le demandeur est prévenu par e-mail et ses données sont effacées.</summary>
    [HttpPost("{id:guid}/refus")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<IActionResult> Refuser(Guid id, DecisionAccesRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var reference = await service.RefuserAsync(id, req.Motif, User.EmployeId(), ct);
        HttpContext.Items[AuditMiddleware.CleComplement] = $"demande={reference}";
        return NoContent();
    }
}
