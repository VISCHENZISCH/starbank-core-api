using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Common;
using StarBank.Application.Conseil;
using StarBank.Application.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/transactions")]
[Authorize(Policy = Politiques.ConsultationClientele)]
public class TransactionsController(TransactionService service) : ControllerBase
{
    public const int TailleMax = 500;
    public const int PeriodeMaxJours = 31;

    /// <summary>Un conseiller est limité aux transactions de son portefeuille (404 sinon) ; les autres rôles voient tout.</summary>
    private Portee PorteeConsultation => Portee.DeConsultation(User.EmployeId(), User.IsInRole(nameof(Role.Conseiller)));

    [HttpGet("{id:guid}")]
    public Task<TransactionDto> Obtenir(Guid id, CancellationToken ct) => service.ObtenirAsync(id, PorteeConsultation, ct);

    /// <summary>Les transactions à valider, les plus anciennes d'abord, avec compte, client et auteur de la saisie.</summary>
    [HttpGet("en-attente")]
    [Authorize(Policy = Politiques.ValidationOperations)]
    public Task<TransactionsEnAttenteDto> ListerEnAttente(CancellationToken ct) => service.ListerEnAttenteAsync(ct);

    /// <summary>
    /// Décisions prises sur [depuis, jusqua[, les plus récentes d'abord. Période de 31 jours au plus, page de 500 au plus (400 sinon).
    /// statut = Validee ou Rejetee ; q cherche dans la référence, le compte, le client et les logins, sans tenir compte de la casse ni des accents.
    /// Le résumé porte sur la période seule.
    /// </summary>
    [HttpGet("decisions")]
    [Authorize(Policy = Politiques.ValidationOperations)]
    public async Task<ActionResult<PageDecisionsDto>> ListerDecisions(
        [FromQuery] DateTimeOffset? depuis, [FromQuery] DateTimeOffset? jusqua, [FromQuery] StatutTransaction? statut,
        [FromQuery] string? q, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int taille = 50)
    {
        if (depuis is null) ModelState.AddModelError(nameof(depuis), "La date de début est obligatoire.");
        if (jusqua is null) ModelState.AddModelError(nameof(jusqua), "La date de fin est obligatoire.");
        if (depuis is { } d && jusqua is { } j && (j <= d || j - d > TimeSpan.FromDays(PeriodeMaxJours)))
            ModelState.AddModelError(nameof(jusqua), $"La période doit être positive et ne pas dépasser {PeriodeMaxJours} jours.");
        if (statut == StatutTransaction.EnAttente)
            ModelState.AddModelError(nameof(statut), "Le statut doit être Validee ou Rejetee.");
        if (taille is < 1 or > TailleMax)
            ModelState.AddModelError(nameof(taille), $"La taille doit être comprise entre 1 et {TailleMax}.");
        if (page < 1)
            ModelState.AddModelError(nameof(page), "La page commence à 1.");
        if (!ModelState.IsValid) return ValidationProblem();

        return await service.ListerDecisionsAsync(depuis!.Value.UtcDateTime, jusqua!.Value.UtcDateTime, statut, q, page, taille, ct);
    }

    /// <summary>
    /// Opérations d'espèces du guichet exécutées sans validation (statut Executee) sur [depuis, jusqua[, les plus récentes d'abord,
    /// avec les totaux de dépôts et de retraits. Période de 31 jours au plus (400 sinon).
    /// </summary>
    [HttpGet("executees")]
    [Authorize(Policy = Politiques.ValidationOperations)]
    public async Task<ActionResult<OperationsExecuteesDto>> ListerExecutees(
        [FromQuery] DateTimeOffset? depuis, [FromQuery] DateTimeOffset? jusqua, CancellationToken ct)
    {
        if (depuis is null) ModelState.AddModelError(nameof(depuis), "La date de début est obligatoire.");
        if (jusqua is null) ModelState.AddModelError(nameof(jusqua), "La date de fin est obligatoire.");
        if (depuis is { } d && jusqua is { } j && (j <= d || j - d > TimeSpan.FromDays(PeriodeMaxJours)))
            ModelState.AddModelError(nameof(jusqua), $"La période doit être positive et ne pas dépasser {PeriodeMaxJours} jours.");
        if (!ModelState.IsValid) return ValidationProblem();

        return await service.ListerExecuteesAsync(depuis!.Value.UtcDateTime, jusqua!.Value.UtcDateTime, ct);
    }

    /// <summary>La décision d'une transaction ; 404 si elle n'existe pas ou n'est pas encore décidée.</summary>
    [HttpGet("{id:guid}/decision")]
    [Authorize(Policy = Politiques.ValidationOperations)]
    public Task<DecisionTransactionDto> ObtenirDecision(Guid id, CancellationToken ct) => service.ObtenirDecisionAsync(id, ct);

    /// <summary>
    /// Enregistre un virement en attente ; aucun mouvement de fonds avant validation. Réservé au conseiller (et à l'administrateur) :
    /// les dépôts et retraits d'espèces passent par POST api/guichet/operations (422 VirementSeulement ici).
    /// </summary>
    [HttpPost]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.GestionClientele)]
    [Consumes("application/xml")]
    public async Task<ActionResult<TransactionDto>> Creer(NouvelleTransactionRequest req, CancellationToken ct)
    {
        var transaction = await service.CreerAsync(req, User.EmployeId(), PorteeConsultation, ct);
        return CreatedAtAction(nameof(Obtenir), new { id = transaction.Id }, transaction);
    }

    /// <summary>
    /// Applique les mouvements sur les soldes et passe la transaction à Validee. Corps facultatif :
    /// &lt;Decision&gt;&lt;Motif&gt;…&lt;/Motif&gt;&lt;/Decision&gt; (500 caractères au plus). 422 : code DejaTraitee ou QuatreYeux.
    /// </summary>
    [HttpPost("{id:guid}/valider")]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.ValidationOperations)]
    public Task<TransactionDto> Valider(Guid id, ValiderTransactionRequest? req, CancellationToken ct)
    {
        var motif = Motif.Nettoyer(req?.Motif);
        if (motif is not null) HttpContext.Items[AuditMiddleware.CleMotif] = motif;
        return service.ValiderAsync(id, User.EmployeId(), motif, ct);
    }

    /// <summary>Motif obligatoire (20 à 500 caractères). 422 : code DejaTraitee ou QuatreYeux.</summary>
    [HttpPost("{id:guid}/rejeter")]
    [AuditTransactionnel]
    [Authorize(Policy = Politiques.ValidationOperations)]
    [Consumes("application/xml")]
    public Task<TransactionDto> Rejeter(Guid id, RejeterTransactionRequest req, CancellationToken ct)
    {
        HttpContext.Items[AuditMiddleware.CleMotif] = req.Motif.Trim();
        return service.RejeterAsync(id, req, User.EmployeId(), ct);
    }
}
