using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Guichet;

/// <summary>Espèces que doit contenir une caisse : le même calcul, que la clôture soit faite par le guichetier ou par un comptable.</summary>
internal static class EspecesAttendues
{
    /// <summary>Jour J = [J 00:00 UTC+1, J+1 00:00 UTC+1[, exprimé en UTC.</summary>
    public static (DateTime Debut, DateTime Fin) Bornes(DateOnly jour)
    {
        // Date venue de l'adresse : « 0001-01-01 » ou « 9999-12-31 » dépasseraient les bornes du calcul.
        jour = jour.Year < 2000 ? new DateOnly(2000, 1, 1) : jour.Year > 2100 ? new DateOnly(2100, 1, 1) : jour;
        var debut = DateTime.SpecifyKind(jour.ToDateTime(TimeOnly.MinValue) - Agence.DecalageUtc, DateTimeKind.Utc);
        return (debut, debut.AddDays(1));
    }

    /// <summary>
    /// Fin de service d'une caisse : sa clôture, ou la fin de son jour si elle est restée ouverte. Plus aucune espèce n'y bouge
    /// ensuite : une décision postérieure se règle dans la caisse suivante du même guichetier.
    /// </summary>
    private static DateTime FinDeService(DateOnly jour, DateTime? clotureeLe)
    {
        var fin = Bornes(jour).Fin;
        return clotureeLe is { } c && c < fin ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : fin;
    }

    /// <summary>
    /// Opérations saisies un jour précédent et réglées dans cette caisse : retraits validés (payés) et dépôts rejetés (rendus),
    /// décidés depuis la fin de service de la caisse précédente.
    /// </summary>
    public static async Task<IQueryable<Transaction>> ReglementsAsync(IStarBankDbContext db, Caisse caisse, CancellationToken ct)
    {
        var (debut, _) = Bornes(caisse.Jour);
        var fin = FinDeService(caisse.Jour, caisse.ClotureeLe);
        var precedente = await db.Caisses.AsNoTracking()
            .Where(c => c.GuichetierId == caisse.GuichetierId && c.Jour < caisse.Jour)
            .OrderByDescending(c => c.Jour).Select(c => new { c.Jour, c.ClotureeLe }).FirstOrDefaultAsync(ct);
        var depuis = precedente is null ? debut : FinDeService(precedente.Jour, precedente.ClotureeLe);
        return db.Transactions.AsNoTracking()
            .Where(t => t.EmployeId == caisse.GuichetierId && t.DateOperation < debut && t.DecideLe >= depuis && t.DecideLe < fin
                        && ((t.Type == TypeTransaction.Retrait && t.Statut == StatutTransaction.Validee)
                            || (t.Type == TypeTransaction.Depot && t.Statut == StatutTransaction.Rejetee)));
    }

    /// <summary>
    /// Fonds d'ouverture + dépôts reçus - retraits payés - règlements d'opérations des jours précédents. Un dépôt est dans le tiroir
    /// dès la saisie et n'en sort que s'il est rejeté ; un retrait n'en sort qu'une fois validé. Une décision prise après la fin de
    /// service ne compte pas ici : elle se règle dans la caisse suivante.
    /// </summary>
    public static async Task<decimal> CalculerAsync(IStarBankDbContext db, Caisse caisse, CancellationToken ct)
    {
        var (debut, fin) = Bornes(caisse.Jour);
        var finDeService = FinDeService(caisse.Jour, caisse.ClotureeLe);
        var operations = await db.Transactions.AsNoTracking()
            .Where(t => t.EmployeId == caisse.GuichetierId && t.DateOperation >= debut && t.DateOperation < fin
                        && (t.Type == TypeTransaction.Depot || t.Type == TypeTransaction.Retrait))
            .Select(t => new { t.Type, t.Statut, t.Montant, t.DecideLe })
            .ToListAsync(ct);
        var recus = operations
            .Where(o => o.Type == TypeTransaction.Depot && (o.Statut != StatutTransaction.Rejetee || o.DecideLe >= finDeService))
            .Sum(o => o.Montant);
        var payes = operations
            .Where(o => o.Type == TypeTransaction.Retrait
                        && (o.Statut == StatutTransaction.Executee || (o.Statut == StatutTransaction.Validee && !(o.DecideLe >= finDeService))))
            .Sum(o => o.Montant);
        var regles = await (await ReglementsAsync(db, caisse, ct)).SumAsync(t => t.Montant, ct);
        return caisse.FondsOuverture + recus - payes - regles;
    }
}
