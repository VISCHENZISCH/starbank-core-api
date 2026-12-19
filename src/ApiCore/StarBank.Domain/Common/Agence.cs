namespace StarBank.Domain.Common;

/// <summary>Le jour de l'agence est celui d'UTC+1, décalage fixe (sans heure d'été).</summary>
public static class Agence
{
    public static readonly TimeSpan DecalageUtc = TimeSpan.FromHours(1);
}
