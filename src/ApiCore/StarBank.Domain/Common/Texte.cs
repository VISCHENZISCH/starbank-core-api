using System.Globalization;
using System.Text;

namespace StarBank.Domain.Common;

/// <summary>Normalisations de texte communes (recherche, numéros de pièce).</summary>
public static class Texte
{
    /// <summary>
    /// Faux pour un caractère de contrôle, invisible (U+202E inverse le sens du texte) ou interdit en XML : PostgreSQL
    /// accepte ces derniers, mais une réponse XML qui les contient est illisible.
    /// </summary>
    private static bool Affichable(Rune r) =>
        Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format) && (r.Value & 0xFFFE) != 0xFFFE;

    public static bool EstAffichable(string texte)
    {
        foreach (var r in texte.EnumerateRunes())
            if (!Affichable(r)) return false;
        return true;
    }

    /// <summary>Remplace chaque caractère non affichable.</summary>
    public static string Nettoyer(string texte, string remplacement = "?")
    {
        if (EstAffichable(texte)) return texte;
        var sb = new StringBuilder();
        foreach (var r in texte.EnumerateRunes())
            sb.Append(Affichable(r) ? r.ToString() : remplacement);
        return sb.ToString();
    }

    /// <summary>Minuscules sans accents, espaces de bord supprimés : « Élodie » devient « elodie ».</summary>
    public static string PourRecherche(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte)) return string.Empty;
        var sb = new StringBuilder();
        foreach (var c in Nettoyer(texte.Trim(), " ").Normalize(NormalizationForm.FormD))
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

    /// <summary>Adresse e-mail masquée pour un journal ou une réponse : première lettre et domaine (« e****@test.bj »).</summary>
    public static string MasquerCourriel(string? adresse)
    {
        var a = adresse?.Trim() ?? string.Empty;
        var arobase = a.IndexOf('@');
        return arobase < 1 ? new string('*', 4) : $"{a[0]}****{a[arobase..]}";
    }

    /// <summary>Même adresse e-mail, aux espaces de bord et à la casse près.</summary>
    public static bool MemeCourriel(string? a, string? b) =>
        string.Equals(a?.Trim() ?? string.Empty, b?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    /// <summary>Longueur d'un numéro de pièce, après normalisation.</summary>
    public const int PieceMin = 5;
    public const int PieceMax = 30;

    /// <summary>Numéro de pièce normalisé : Trim, majuscules invariantes, sans espaces ni tirets.</summary>
    public static string NumeroPiece(string? numero) =>
        string.IsNullOrWhiteSpace(numero)
            ? string.Empty
            : new string(numero.Trim().ToUpperInvariant().Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
}
