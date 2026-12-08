using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Securite;
using StarBank.Application.Comptes;
using StarBank.Application.Transactions;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/comptes")]
[Authorize(Policy = Politiques.ConsultationClientele)]
public class ComptesController(CompteService service) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public Task<CompteDto> Obtenir(Guid id, CancellationToken ct) => service.ObtenirAsync(id, ct);

    [HttpPost]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<ActionResult<CompteDto>> Ouvrir(OuvrirCompteRequest req, CancellationToken ct)
    {
        var compte = await service.OuvrirAsync(req, ct);
        return CreatedAtAction(nameof(Obtenir), new { id = compte.Id }, compte);
    }

    [HttpPost("{id:guid}/bloquer")]
    [Authorize(Policy = Politiques.GestionClientele)]
    public Task<CompteDto> Bloquer(Guid id, CancellationToken ct) => service.BloquerAsync(id, ct);

    [HttpPost("{id:guid}/debloquer")]
    [Authorize(Policy = Politiques.GestionClientele)]
    public Task<CompteDto> Debloquer(Guid id, CancellationToken ct) => service.DebloquerAsync(id, ct);

    /// <summary>Historique : transactions où le compte est source ou destination.</summary>
    [HttpGet("{id:guid}/transactions")]
    public Task<TransactionListeDto> Transactions(Guid id, CancellationToken ct) =>
        service.ListerTransactionsAsync(id, ct);
}
