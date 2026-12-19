using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Comptes;
using StarBank.Application.Conseil;
using StarBank.Application.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/comptes")]
[Authorize(Policy = Politiques.ConsultationClientele)]
public class ComptesController(CompteService service) : ControllerBase
{
    /// <summary>Un conseiller est limité aux comptes de son portefeuille (404 hors portefeuille) ; les autres rôles voient tout.</summary>
    private Portee PorteeConsultation => Portee.DeConsultation(User.EmployeId(), User.IsInRole(nameof(Role.Conseiller)));

    private void Suivre(Guid clientId) => HttpContext.Items[AuditMiddleware.CleClientId] = clientId;

    [HttpGet("{id:guid}")]
    public async Task<CompteDto> Obtenir(Guid id, CancellationToken ct)
    {
        var compte = await service.ObtenirAsync(PorteeConsultation, id, ct);
        Suivre(compte.ClientId);
        return compte;
    }

    /// <summary>
    /// Ouvre un compte pour un client du portefeuille : 201 (404 hors portefeuille). Avec l'en-tête Idempotency-Key déjà vu : 200 et
    /// le compte ouvert la première fois. Refus 422 : TypeCompteIncoherent, CompteSourceInvalide, CompteBloque, SoldeInsuffisant,
    /// DeviseDifferente, CleUtilisee. Le motif est inscrit au journal d'audit.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<ActionResult<CompteDto>> Ouvrir(
        OuvrirCompteRequest req, [FromHeader(Name = "Idempotency-Key")] Guid? cle, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        var (compte, cree) = await service.OuvrirAsync(
            req, PorteeConsultation, User.EmployeId(), cle, ct);
        Suivre(compte.ClientId);
        return cree ? CreatedAtAction(nameof(Obtenir), new { id = compte.Id }, compte) : Ok(compte);
    }

    [HttpPost("{id:guid}/bloquer")]
    [Authorize(Policy = Politiques.GestionClientele)]
    public async Task<CompteDto> Bloquer(Guid id, CancellationToken ct)
    {
        var compte = await service.BloquerAsync(PorteeConsultation, id, ct);
        Suivre(compte.ClientId);
        return compte;
    }

    [HttpPost("{id:guid}/debloquer")]
    [Authorize(Policy = Politiques.GestionClientele)]
    public async Task<CompteDto> Debloquer(Guid id, CancellationToken ct)
    {
        var compte = await service.DebloquerAsync(PorteeConsultation, id, ct);
        Suivre(compte.ClientId);
        return compte;
    }

    /// <summary>Historique : transactions où le compte est source ou destination.</summary>
    [HttpGet("{id:guid}/transactions")]
    public Task<TransactionListeDto> Transactions(Guid id, CancellationToken ct) =>
        service.ListerTransactionsAsync(PorteeConsultation, id, ct);
}
