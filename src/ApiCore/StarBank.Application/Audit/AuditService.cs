using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Common;

namespace StarBank.Application.Audit;

/// <summary>Consultation du journal (lecture seule : aucune route ne modifie ni ne supprime une entrée).</summary>
public class AuditService(IStarBankDbContext db)
{
    public const int TailleMax = 500;

    /// <summary>Valeur de « famille » qui ne garde que les refus et erreurs (résultat 4xx ou 5xx).</summary>
    public const string FamilleRefus = "refus";

    public async Task<JournalAuditListeDto> RechercherAsync(
        Guid? employeId, DateTimeOffset? depuis, DateTimeOffset? jusqua, string? resultat,
        string? q, bool? sensible, string? famille, int page, int taille, CancellationToken ct)
    {
        (page, taille) = Pagination.Borner(page, taille, TailleMax);

        // Le résumé ne suit que la période : on y lit la proportion de sensibles ou de refus, pas celle d'une recherche.
        var periode = db.JournauxAudit.AsNoTracking();
        if (depuis is not null) periode = periode.Where(j => j.Horodatage >= depuis.Value.UtcDateTime);
        if (jusqua is not null) periode = periode.Where(j => j.Horodatage <= jusqua.Value.UtcDateTime);

        var requete = periode;
        if (employeId is not null) requete = requete.Where(j => j.EmployeId == employeId);
        if (!string.IsNullOrWhiteSpace(resultat)) requete = requete.Where(j => j.Resultat == resultat);
        if (Texte.PourRecherche(q) is { Length: > 0 } recherche) requete = requete.Where(j => j.Recherche.Contains(recherche));
        if (sensible == true) requete = requete.Where(j => j.Sensible);
        if (string.Equals(famille?.Trim(), FamilleRefus, StringComparison.OrdinalIgnoreCase))
            requete = requete.Where(j => j.Resultat.StartsWith("4") || j.Resultat.StartsWith("5"));

        var total = await requete.CountAsync(ct);
        var elements = await requete
            .OrderByDescending(j => j.Horodatage).ThenByDescending(j => j.Id) // départage : aucune ligne sautée ni répétée d'une page à l'autre
            .Skip(Pagination.Decalage(page, taille)).Take(taille)
            .Select(j => new JournalAuditDto
            {
                Id = j.Id, Horodatage = j.Horodatage, EmployeId = j.EmployeId,
                Login = j.Employe != null ? j.Employe.Login : null,
                Action = j.Action, Ressource = j.Ressource, AdresseIp = j.AdresseIp, Resultat = j.Resultat,
                Libelle = j.Libelle, Sensible = j.Sensible, Motif = j.Motif
            })
            .ToListAsync(ct);

        var resume = new ResumeAuditDto
        {
            Evenements = await periode.CountAsync(ct),
            Sensibles = await periode.CountAsync(j => j.Sensible, ct),
            Refuses = await periode.CountAsync(j => j.Resultat.StartsWith("4") || j.Resultat.StartsWith("5"), ct),
            Employes = await periode.Where(j => j.EmployeId != null).Select(j => j.EmployeId).Distinct().CountAsync(ct)
        };

        return new JournalAuditListeDto { Total = total, Page = page, Taille = taille, Resume = resume, Elements = elements };
    }
}
