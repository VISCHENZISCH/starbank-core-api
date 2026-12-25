using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Employes;

namespace StarBank.Api.Controllers;

[ApiController]
[Route("api/employes")]
[Authorize(Policy = Politiques.GestionEmployes)]
public class EmployesController(EmployeService service) : ControllerBase
{
    [HttpGet]
    public Task<EmployeListeDto> Lister(CancellationToken ct) => service.ListerAsync(ct);

    [HttpGet("{id:guid}")]
    public Task<EmployeDto> Obtenir(Guid id, CancellationToken ct) => service.ObtenirAsync(id, ct);

    /// <summary>Les 50 dernières entrées du journal d'audit qui concernent cet employé.</summary>
    [HttpGet("{id:guid}/journal")]
    public Task<JournalEmployeDto> Journal(Guid id, CancellationToken ct) => service.JournalAsync(id, ct);

    /// <summary>
    /// 201 à la création. Avec l'en-tête Idempotency-Key déjà vu : 200 et le compte créé la première fois.
    /// Un matricule ou un login déjà pris : 409 avec l'extension « champ ».
    /// </summary>
    [HttpPost]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public async Task<ActionResult<EmployeDto>> Creer(
        NouvelEmployeRequest req, [FromHeader(Name = "Idempotency-Key")] Guid? cle, CancellationToken ct)
    {
        var (employe, cree) = await service.CreerAsync(req, User.EmployeId(), cle, ct);
        // L'identifiant n'est pas dans le chemin (POST api/employes) : l'audit le porte en complément, le journal de l'employé le retrouve.
        HttpContext.Items[AuditMiddleware.CleComplement] = EmployeService.MarqueCreation(employe.Id);
        return cree ? CreatedAtAction(nameof(Obtenir), new { id = employe.Id }, employe) : Ok(employe);
    }

    /// <summary>Coupe l'accès immédiatement, y compris pour les jetons déjà émis. Motif obligatoire.</summary>
    [HttpPost("{id:guid}/desactiver")]
    [AuditTransactionnel(IsolationLevel.Serializable)]
    [Consumes("application/xml")]
    public Task<EmployeDto> Desactiver(Guid id, ChangementEtatRequest req, CancellationToken ct)
    {
        EnregistrerMotif(req.Motif);
        return service.DesactiverAsync(id, User.EmployeId(), ct);
    }

    [HttpPost("{id:guid}/reactiver")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<EmployeDto> Reactiver(Guid id, ChangementEtatRequest req, CancellationToken ct)
    {
        EnregistrerMotif(req.Motif);
        return service.ReactiverAsync(id, User.EmployeId(), ct);
    }

    /// <summary>Les jetons émis avec l'ancien rôle deviennent invalides immédiatement. Motif obligatoire ; le rôle demandé est noté à l'audit.</summary>
    [HttpPut("{id:guid}/role")]
    [AuditTransactionnel(IsolationLevel.Serializable)]
    [Consumes("application/xml")]
    public Task<EmployeDto> ChangerRole(Guid id, ChangerRoleRequest req, CancellationToken ct)
    {
        EnregistrerMotif(req.Motif);
        HttpContext.Items[AuditMiddleware.CleComplement] = $"role={req.Role}";
        return service.ChangerRoleAsync(id, req, User.EmployeId(), ct);
    }

    [HttpPost("{id:guid}/reinitialiser-mot-de-passe")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<EmployeDto> ReinitialiserMotDePasse(Guid id, ReinitialiserMotDePasseRequest req, CancellationToken ct)
    {
        EnregistrerMotif(req.Motif);
        return service.ReinitialiserMotDePasseAsync(id, req, User.EmployeId(), ct);
    }

    /// <summary>Envoie à l'employé un lien à usage unique pour choisir son mot de passe. Motif obligatoire.</summary>
    [HttpPost("{id:guid}/lien-mot-de-passe")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<EmployeDto> EnvoyerLien(Guid id, ChangementEtatRequest req, CancellationToken ct)
    {
        EnregistrerMotif(req.Motif);
        return service.EnvoyerLienAsync(id, User.EmployeId(), ct);
    }

    /// <summary>Change ou retire l'adresse e-mail ; l'ancienne est prévenue. Motif obligatoire.</summary>
    [HttpPut("{id:guid}/courriel")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<EmployeDto> ModifierCourriel(Guid id, ModifierCourrielRequest req, CancellationToken ct)
    {
        EnregistrerMotif(req.Motif);
        return service.ModifierCourrielAsync(id, req, User.EmployeId(), ct);
    }

    /// <summary>Efface l'enrôlement du second facteur et coupe les sessions : l'employé se réenrôlera à sa prochaine connexion.</summary>
    [HttpPost("{id:guid}/reinitialiser-second-facteur")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<EmployeDto> ReinitialiserSecondFacteur(Guid id, ChangementEtatRequest req, CancellationToken ct)
    {
        EnregistrerMotif(req.Motif);
        return service.ReinitialiserSecondFacteurAsync(id, User.EmployeId(), ct);
    }

    private void EnregistrerMotif(string motif) => HttpContext.Items[AuditMiddleware.CleMotif] = motif.Trim();
}
