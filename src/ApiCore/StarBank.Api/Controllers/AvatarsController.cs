using Microsoft.AspNetCore.Mvc;
using StarBank.Api.Audit;
using StarBank.Api.Securite;
using StarBank.Application.Avatars;

namespace StarBank.Api.Controllers;

/// <summary>Images des employés : ouvert à tout employé connecté (policy de repli), écriture sur la sienne seulement.</summary>
[ApiController]
[Route("api/avatars")]
public class AvatarsController(AvatarService service) : ControllerBase
{
    [HttpGet]
    public Task<AvatarListeDto> Lister(CancellationToken ct) => service.ListerAsync(ct);

    /// <summary>404 si l'employé n'a pas envoyé de photo.</summary>
    [HttpGet("{employeId:guid}/photo")]
    public Task<PhotoDto> Photo(Guid employeId, CancellationToken ct) => service.PhotoAsync(employeId, ct);

    [HttpPut("moi/dessin")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    public Task<AvatarDto> ChoisirDessin(ChoixDessinRequest req, CancellationToken ct) =>
        service.ChoisirDessinAsync(User.EmployeId(), req.Dessin, ct);

    /// <summary>Remplace le dessin ou la photo précédente. 422 si l'image dépasse 600 Ko ou n'est ni JPEG, ni PNG, ni WebP.</summary>
    [HttpPut("moi/photo")]
    [AuditTransactionnel]
    [Consumes("application/xml")]
    [RequestSizeLimit(1024 * 1024)]
    public Task<AvatarDto> EnregistrerPhoto(NouvellePhotoRequest req, CancellationToken ct) =>
        service.EnregistrerPhotoAsync(User.EmployeId(), req.Contenu, ct);
}
