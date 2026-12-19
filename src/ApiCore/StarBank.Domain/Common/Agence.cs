namespace StarBank.Domain.Common;

/// <summary>Le jour de l'agence est celui d'UTC+1, décalage fixe (sans heure d'été).</summary>
public static class Agence
{
    public static readonly TimeSpan DecalageUtc = TimeSpan.FromHours(1);

    /// <summary>Jour de l'agence d'un instant UTC.</summary>
    public static DateOnly Jour(DateTime utc) =>
        DateOnly.FromDateTime(DateTime.SpecifyKind(utc, DateTimeKind.Utc).Add(DecalageUtc));

    /// <summary>Premier instant (UTC) du mois de l'agence qui contient <paramref name="maintenant"/>.</summary>
    public static DateTime DebutDuMois(DateTimeOffset maintenant)
    {
        var local = maintenant.ToOffset(DecalageUtc);
        return DateTime.SpecifyKind(new DateTime(local.Year, local.Month, 1) - DecalageUtc, DateTimeKind.Utc);
    }
}
