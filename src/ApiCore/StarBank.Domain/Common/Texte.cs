using System.Globalization;
using System.Text;

namespace StarBank.Domain.Common;

/// <summary>Normalisations de texte communes (recherche, numéros de pièce).</summary>
public static class Texte
{
    /// <summary>Minuscules sans accents, espaces de bord supprimés : « Élodie » devient « elodie ».</summary>
    public static string PourRecherche(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte)) return string.Empty;
        var sb = new StringBuilder();
        foreach (var c in texte.Trim().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Longueur d'un numéro de pièce, après normalisation.</summary>
    public const int PieceMin = 5;
    public const int PieceMax = 30;

    /// <summary>Numéro de pièce normalisé : Trim, majuscules invariantes, sans espaces ni tirets.</summary>
    public static string NumeroPiece(string? numero) =>
        string.IsNullOrWhiteSpace(numero)
            ? string.Empty
            : new string(numero.Trim().ToUpperInvariant().Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
}
