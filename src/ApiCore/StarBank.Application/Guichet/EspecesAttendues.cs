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

    /// <summary>Fonds d'ouverture + dépôts - retraits ; un dépôt en attente est déjà dans le tiroir, un retrait en attente n'en est pas sorti.</summary>
    public static async Task<decimal> CalculerAsync(IStarBankDbContext db, Caisse caisse, CancellationToken ct)
    {
        var (debut, fin) = Bornes(caisse.Jour);
        var operations = await db.Transactions.AsNoTracking()
            .Where(t => t.EmployeId == caisse.GuichetierId && t.DateOperation >= debut && t.DateOperation < fin
                        && (t.Type == TypeTransaction.Depot || t.Type == TypeTransaction.Retrait))
            .Select(t => new { t.Type, t.Statut, t.Montant })
            .ToListAsync(ct);
        decimal Somme(TypeTransaction sens, Func<StatutTransaction, bool> statuts) =>
            operations.Where(o => o.Type == sens && statuts(o.Statut)).Sum(o => o.Montant);
        static bool Encaissee(StatutTransaction s) => s is StatutTransaction.Executee or StatutTransaction.Validee;
        return caisse.FondsOuverture
            + Somme(TypeTransaction.Depot, Encaissee) - Somme(TypeTransaction.Retrait, Encaissee)
            + Somme(TypeTransaction.Depot, s => s == StatutTransaction.EnAttente);
    }
}
