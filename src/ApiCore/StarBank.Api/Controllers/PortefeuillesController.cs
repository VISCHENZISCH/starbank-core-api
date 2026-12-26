using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Clients;

namespace StarBank.Api.Controllers;

/// <summary>Répartition des clients entre les conseillers : réservé à l'administrateur.</summary>
[ApiController]
[Route("api/admin/portefeuilles")]
[Authorize(Policy = Politiques.Administration)]
public class PortefeuillesController(PortefeuilleService service) : ControllerBase
{
    /// <summary>Conseillers actifs et employés qui gardent des clients, avec le nombre de clients de chacun.</summary>
    [HttpGet]
    public Task<PortefeuillesDto> Lister(CancellationToken ct) => service.ListerAsync(ct);

    /// <summary>
    /// Donne tous les clients d'un employé (ou les clients sans conseiller, si DeId est absent) à un conseiller actif.
    /// Motif obligatoire. 422 : MemeConseiller, ConseillerInvalide ou SansClient.
    /// </summary>
    [HttpPost("transfert")]
    [AuditTransactionnel(IsolationLevel.Serializable)] // le nouveau conseiller ne doit pas être désactivé au même instant
    [Consumes("application/xml")]
    public async Task<PortefeuilleTransfereDto> Transferer(TransfererPortefeuilleRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var (clients, de, vers) = await service.TransfererAsync(req.DeId, req.VersId!.Value, ct);
        HttpContext.Items[AuditMiddleware.CleComplement] = $"de={de}, vers={vers}, clients={clients}";
        return new PortefeuilleTransfereDto { Clients = clients };
    }
}
