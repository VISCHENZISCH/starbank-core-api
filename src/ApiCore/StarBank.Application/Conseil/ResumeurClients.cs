using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Domain.Enums;

namespace StarBank.Application.Conseil;

/// <summary>Résumé d'un client (comptes, encours, accès, dernière opération), calculé en SQL pour une liste d'identifiants.</summary>
public class ResumeurClients(IStarBankDbContext db)
{
    public async Task<Dictionary<Guid, ClientResumeDto>> ResumerAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new();

        var lignes = await db.Clients.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new
            {
                c.Id, c.Prenom, c.Nom, c.Type, c.NumeroClient,
                NombreComptes = c.Comptes.Count(),
                Encours = c.Comptes.Sum(x => (decimal?)x.Solde) ?? 0m,
                Etat = c.Acces == null ? (EtatAcces?)null : c.Acces.Etat
            })
            .ToListAsync(ct);

        var derniere = await DernieresOperationsAsync(ids, ct);

        return lignes.ToDictionary(l => l.Id, l => new ClientResumeDto
        {
            Id = l.Id, Prenom = l.Prenom, Nom = l.Nom, Type = l.Type, NumeroClient = l.NumeroClient,
            NombreComptes = l.NombreComptes, Encours = l.Encours,
            Acces = l.Etat switch { EtatAcces.Actif => EtatAccesClient.Actif, EtatAcces.Gele => EtatAccesClient.Gele, _ => EtatAccesClient.SansAcces },
            DerniereOperation = derniere.TryGetValue(l.Id, out var d) ? d : null
        });
    }

    /// <summary>Dernière opération exécutée ou validée par client : un compte débité ou crédité compte pour son titulaire.</summary>
    private async Task<Dictionary<Guid, DateTime>> DernieresOperationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var sorties = await db.Transactions.AsNoTracking()
            .Where(t => (t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee)
                        && ids.Contains(t.CompteSource!.ClientId))
            .GroupBy(t => t.CompteSource!.ClientId)
            .Select(g => new { Id = g.Key, Date = g.Max(t => t.DecideLe ?? t.DateOperation) })
            .ToListAsync(ct);
        var entrees = await db.Transactions.AsNoTracking()
            .Where(t => (t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee)
                        && t.CompteDestination != null && ids.Contains(t.CompteDestination.ClientId))
            .GroupBy(t => t.CompteDestination!.ClientId)
            .Select(g => new { Id = g.Key, Date = g.Max(t => t.DecideLe ?? t.DateOperation) })
            .ToListAsync(ct);

        var resultat = new Dictionary<Guid, DateTime>();
        foreach (var l in sorties.Concat(entrees))
        {
            var date = DateTime.SpecifyKind(l.Date, DateTimeKind.Utc);
            if (!resultat.TryGetValue(l.Id, out var actuelle) || date > actuelle) resultat[l.Id] = date;
        }
        return resultat;
    }
}
