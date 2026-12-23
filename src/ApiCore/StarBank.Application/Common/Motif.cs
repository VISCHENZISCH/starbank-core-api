using System.ComponentModel.DataAnnotations;

namespace StarBank.Application.Common;

/// <summary>Règle unique du motif d'une action sensible : de 20 à 500 caractères, espaces de bord exclus.</summary>
public static class Motif
{
    public const int Min = 20;
    public const int Max = 500;

    /// <summary>Motif sans espaces de bord, ou null s'il est vide.</summary>
    public static string? Nettoyer(string? motif) => string.IsNullOrWhiteSpace(motif) ? null : motif.Trim();

    public static bool Valide(string? motif) => Nettoyer(motif)?.Length is >= Min and <= Max;

    /// <summary>Erreur de validation (400) d'un motif obligatoire, sur le champ « Motif » de la requête.</summary>
    public static IEnumerable<ValidationResult> Verifier(string? motif)
    {
        if (!Valide(motif))
            yield return new ValidationResult($"Le motif doit faire entre {Min} et {Max} caractères.", ["Motif"]);
    }
}
