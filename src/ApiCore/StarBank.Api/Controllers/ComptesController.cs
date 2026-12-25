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
    [AuditTransactionnel]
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

    /// <summary>
    /// Bloque le compte (motif de 20 à 500 caractères, inscrit au journal d'audit) : 200 avec le compte. 404 hors portefeuille ;
    /// 409 « SansEffet » si le compte est déjà bloqué.
    /// </summary>
    [HttpPost("{id:guid}/bloquer")]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public Task<CompteDto> Bloquer(Guid id, DecisionAccesRequest req, CancellationToken ct) => DefinirBlocageAsync(id, req, true, ct);

    /// <summary>Débloque le compte (même motif) : 200 avec le compte. 404 hors portefeuille ; 409 « SansEffet » si le compte n'est pas bloqué.</summary>
    [HttpPost("{id:guid}/debloquer")]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public Task<CompteDto> Debloquer(Guid id, DecisionAccesRequest req, CancellationToken ct) => DefinirBlocageAsync(id, req, false, ct);

    private async Task<CompteDto> DefinirBlocageAsync(Guid id, DecisionAccesRequest req, bool bloque, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        // Le client est inscrit au journal même quand l'action est refusée (409).
        Suivre((await service.ObtenirAsync(PorteeConsultation, id, ct)).ClientId);
        return bloque
            ? await service.BloquerAsync(PorteeConsultation, id, ct)
            : await service.DebloquerAsync(PorteeConsultation, id, ct);
    }

    /// <summary>
    /// Historique : transactions où le compte est source ou destination, les plus récentes d'abord. Une page (50 par défaut, 200 au plus ;
    /// 400 au-delà), avec le total en attributs de la racine.
    /// </summary>
    [HttpGet("{id:guid}/transactions")]
    public async Task<ActionResult<TransactionListeDto>> Transactions(
        Guid id, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int taille = CompteService.TransactionsParDefaut)
    {
        if (page < 1) ModelState.AddModelError(nameof(page), "La page commence à 1.");
        if (taille is < 1 or > CompteService.TransactionsMax)
            ModelState.AddModelError(nameof(taille), $"La taille doit être comprise entre 1 et {CompteService.TransactionsMax}.");
        if (!ModelState.IsValid) return ValidationProblem();

        Suivre((await service.ObtenirAsync(PorteeConsultation, id, ct)).ClientId);
        return await service.ListerTransactionsAsync(PorteeConsultation, id, page, taille, ct);
    }
}
