using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

    [HttpPost]
    [Consumes("application/xml")]
    public async Task<ActionResult<EmployeDto>> Creer(NouvelEmployeRequest req, CancellationToken ct)
    {
        var employe = await service.CreerAsync(req, User.EmployeId(), ct);
        return CreatedAtAction(nameof(Obtenir), new { id = employe.Id }, employe);
    }

    /// <summary>Coupe l'accès immédiatement, y compris pour les jetons déjà émis.</summary>
    [HttpPost("{id:guid}/desactiver")]
    public Task<EmployeDto> Desactiver(Guid id, CancellationToken ct) =>
        service.DesactiverAsync(id, User.EmployeId(), ct);

    [HttpPost("{id:guid}/reactiver")]
    public Task<EmployeDto> Reactiver(Guid id, CancellationToken ct) =>
        service.ReactiverAsync(id, User.EmployeId(), ct);

    /// <summary>Les jetons émis avec l'ancien rôle deviennent invalides immédiatement.</summary>
    [HttpPut("{id:guid}/role")]
    [Consumes("application/xml")]
    public Task<EmployeDto> ChangerRole(Guid id, ChangerRoleRequest req, CancellationToken ct) =>
        service.ChangerRoleAsync(id, req, User.EmployeId(), ct);

    [HttpPost("{id:guid}/reinitialiser-mot-de-passe")]
    [Consumes("application/xml")]
    public Task<EmployeDto> ReinitialiserMotDePasse(Guid id, ReinitialiserMotDePasseRequest req, CancellationToken ct) =>
        service.ReinitialiserMotDePasseAsync(id, req, User.EmployeId(), ct);
}
