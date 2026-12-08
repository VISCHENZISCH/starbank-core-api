using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;

namespace StarBank.Application.Audit;

/// <summary>Consultation du journal (lecture seule : aucune route ne modifie ni ne supprime une entrée).</summary>
public class AuditService(IStarBankDbContext db)
{
    public const int TailleMax = 200;

    public async Task<JournalAuditListeDto> RechercherAsync(
        Guid? employeId, DateTimeOffset? depuis, DateTimeOffset? jusqua, string? resultat,
        int page, int taille, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        taille = Math.Clamp(taille, 1, TailleMax);

        var requete = db.JournauxAudit.AsNoTracking();
        if (employeId is not null) requete = requete.Where(j => j.EmployeId == employeId);
        if (depuis is not null) requete = requete.Where(j => j.Horodatage >= depuis.Value.UtcDateTime);
        if (jusqua is not null) requete = requete.Where(j => j.Horodatage <= jusqua.Value.UtcDateTime);
        if (!string.IsNullOrWhiteSpace(resultat)) requete = requete.Where(j => j.Resultat == resultat);

        var total = await requete.CountAsync(ct);
        var elements = await requete
            .OrderByDescending(j => j.Horodatage)
            .Skip((page - 1) * taille).Take(taille)
            .Select(j => new JournalAuditDto
            {
                Id = j.Id, Horodatage = j.Horodatage, EmployeId = j.EmployeId,
                Login = j.Employe != null ? j.Employe.Login : null,
                Action = j.Action, Ressource = j.Ressource, AdresseIp = j.AdresseIp, Resultat = j.Resultat
            })
            .ToListAsync(ct);

        return new JournalAuditListeDto { Total = total, Page = page, Taille = taille, Elements = elements };
    }
}
