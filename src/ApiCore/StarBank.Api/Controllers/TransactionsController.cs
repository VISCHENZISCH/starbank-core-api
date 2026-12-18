using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Securite;
using StarBank.Application.Transactions;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/transactions")]
[Authorize(Policy = Politiques.ConsultationClientele)]
public class TransactionsController(TransactionService service) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public Task<TransactionDto> Obtenir(Guid id, CancellationToken ct) => service.ObtenirAsync(id, ct);

    /// <summary>Enregistre l'opération en attente ; aucun mouvement de fonds avant validation.</summary>
    [HttpPost]
    [Authorize(Policy = Politiques.SaisieOperations)]
    [Consumes("application/xml")]
    public async Task<ActionResult<TransactionDto>> Creer(NouvelleTransactionRequest req, CancellationToken ct)
    {
        var transaction = await service.CreerAsync(req, User.EmployeId(), ct);
        return CreatedAtAction(nameof(Obtenir), new { id = transaction.Id }, transaction);
    }

    /// <summary>Applique les mouvements sur les soldes et passe la transaction à Validee.</summary>
    [HttpPost("{id:guid}/valider")]
    [Authorize(Policy = Politiques.ValidationOperations)]
    public Task<TransactionDto> Valider(Guid id, CancellationToken ct) => service.ValiderAsync(id, User.EmployeId(), ct);

    [HttpPost("{id:guid}/rejeter")]
    [Authorize(Policy = Politiques.ValidationOperations)]
    [Consumes("application/xml")]
    public Task<TransactionDto> Rejeter(Guid id, RejeterTransactionRequest req, CancellationToken ct) =>
        service.RejeterAsync(id, req, ct);
}
