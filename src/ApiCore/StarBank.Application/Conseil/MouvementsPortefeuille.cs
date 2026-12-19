using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Domain.Enums;

namespace StarBank.Application.Conseil;

/// <summary>
/// Mouvements de fonds (opérations exécutées ou validées) touchant un portefeuille : base commune de la variation d'encours du
/// résumé du portefeuille et du tableau de bord (variation de la période, encours reconstitué à rebours).
/// </summary>
public class MouvementsPortefeuille(IStarBankDbContext db)
{
    /// <summary>Un mouvement. <see cref="Source"/> / <see cref="Destination"/> : le compte débité / crédité est du portefeuille. <see cref="Date"/> en UTC.</summary>
    public sealed record Mouvement(TypeTransaction Type, decimal Montant, bool Source, bool Destination, DateTime Date)
    {
        /// <summary>Effet sur l'encours du portefeuille : un dépôt crédite, un retrait débite, un virement débite la source et crédite la destination.</summary>
        public decimal Effet => Type switch
        {
            TypeTransaction.Depot => Source ? Montant : 0m,
            TypeTransaction.Retrait => Source ? -Montant : 0m,
            _ => (Destination ? Montant : 0m) - (Source ? Montant : 0m)
        };
    }

    /// <summary>Mouvements datés à partir de <paramref name="depuis"/> (UTC) : date d'opération si exécutée, date de décision si validée.</summary>
    public async Task<List<Mouvement>> ListerAsync(Portee portee, DateTime depuis, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        var lignes = await db.Transactions.AsNoTracking()
            .Where(t => (t.Statut == StatutTransaction.Executee && t.DateOperation >= depuis)
                        || (t.Statut == StatutTransaction.Validee && t.DecideLe >= depuis))
            .Select(t => new
            {
                t.Type, t.Montant,
                Date = t.Statut == StatutTransaction.Validee ? t.DecideLe!.Value : t.DateOperation,
                Source = tous || t.CompteSource!.Client!.ConseillerId == conseiller,
                Destination = t.CompteDestination != null && (tous || t.CompteDestination.Client!.ConseillerId == conseiller)
            })
            .Where(m => m.Source || m.Destination)
            .ToListAsync(ct);
        return lignes.Select(l => new Mouvement(l.Type, l.Montant, l.Source, l.Destination, DateTime.SpecifyKind(l.Date, DateTimeKind.Utc))).ToList();
    }

    /// <summary>Variation en % de l'encours actuel contre l'encours d'avant ces mouvements (0 si l'encours de départ n'est pas positif).</summary>
    public static decimal VariationPourcent(IEnumerable<Mouvement> mouvements, decimal encours)
    {
        var variation = mouvements.Sum(m => m.Effet);
        var debut = encours - variation;
        return debut > 0 ? Math.Round(variation / debut * 100m, 1) : 0m;
    }
}
