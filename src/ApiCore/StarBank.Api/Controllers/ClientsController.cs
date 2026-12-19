using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Securite;
using StarBank.Application.Clients;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/clients")]
[Authorize(Policy = Politiques.ConsultationClientele)]
public class ClientsController(ClientService service) : ControllerBase
{
    [HttpGet]
    public Task<ClientListeDto> Lister(CancellationToken ct) => service.ListerAsync(ct);

    /// <summary>Détail du client avec ses comptes.</summary>
    [HttpGet("{id:guid}")]
    public Task<ClientDto> Obtenir(Guid id, CancellationToken ct) => service.ObtenirAsync(id, ct);

    /// <summary>Crée le client et ouvre son compte principal.</summary>
    [HttpPost]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<ActionResult<ClientDto>> Creer(NouveauClientRequest req, CancellationToken ct)
    {
        var client = await service.CreerAsync(req, ct);
        return CreatedAtAction(nameof(Obtenir), new { id = client.Id }, client);
    }

    /// <summary>Renseigne la pièce d'identité d'un client existant : 204. Le numéro n'est jamais conservé ni journalisé.</summary>
    [HttpPut("{id:guid}/piece")]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<IActionResult> DefinirPiece(Guid id, PieceClientRequest req, CancellationToken ct)
    {
        await service.DefinirPieceAsync(id, req, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public Task<ClientDto> Modifier(Guid id, ModifierClientRequest req, CancellationToken ct) =>
        service.ModifierAsync(id, req, ct);
}
