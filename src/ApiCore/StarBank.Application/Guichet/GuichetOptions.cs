namespace StarBank.Application.Guichet;

/// <summary>Règles du guichet (section « Guichet » de la configuration).</summary>
public sealed class GuichetOptions
{
    public const string Section = "Guichet";

    /// <summary>Au-delà de ce montant, l'opération attend la validation d'un comptable.</summary>
    public decimal SeuilValidation { get; set; } = 1_000_000m;
    public decimal MontantMinimum { get; set; } = 1_000m;
    public decimal MontantMaximum { get; set; } = 50_000_000m;
    public decimal FondsMaximum { get; set; } = 100_000_000m;

    /// <summary>Une configuration incohérente (seuil négatif, minimum au-dessus du maximum) empêche le démarrage au lieu de fausser les contrôles.</summary>
    public bool Coherentes() =>
        SeuilValidation >= 0 && FondsMaximum >= 0 && MontantMinimum > 0 && MontantMaximum >= MontantMinimum;
}
