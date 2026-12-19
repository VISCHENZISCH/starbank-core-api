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

    /// <summary>Chiffres seuls d'un numéro de téléphone : « +229 01 97 45 45 12 » devient « 2290197454512 ».</summary>
    public static string Chiffres(string? texte) =>
        string.IsNullOrEmpty(texte) ? string.Empty : new string(texte.Where(char.IsAsciiDigit).ToArray());

    /// <summary>Téléphone masqué pour un journal ou une réponse : seuls les 4 derniers chiffres restent visibles (« **** 45 12 »).</summary>
    public static string MasquerTelephone(string? telephone)
    {
        var chiffres = Chiffres(telephone);
        return chiffres.Length <= 4 ? new string('*', 4) : $"**** {chiffres[^4..^2]} {chiffres[^2..]}";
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
