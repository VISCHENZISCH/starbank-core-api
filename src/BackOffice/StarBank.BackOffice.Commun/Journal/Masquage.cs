using System.Text.RegularExpressions;

namespace StarBank.BackOffice.Commun.Journal;

/// <summary>
/// Masquage des données personnelles avant journalisation ou affichage :
/// « +229 01 97 45 45 12 » → « +229 01 •• •• 45 12 », « a.houenou@mail.bj » → « a.h•••••@mail.bj ».
/// </summary>
public static partial class Masquage
{
    private const char Point = '•';

    public static string Telephone(string? telephone)
    {
        if (string.IsNullOrWhiteSpace(telephone)) return string.Empty;
        var chiffres = telephone.Count(char.IsDigit);
        if (chiffres <= 4) return new string(Point, chiffres);

        // On garde l'indicatif (préfixe +XXX), les 2 premiers et les 4 derniers chiffres du numéro.
        var aGarderDebut = telephone.TrimStart().StartsWith('+') ? IndicatifLongueur(telephone) + 2 : 2;
        var aGarderFin = 4;
        var resultat = new char[telephone.Length];
        var rang = 0;
        for (var i = 0; i < telephone.Length; i++)
        {
            var c = telephone[i];
            if (!char.IsDigit(c)) { resultat[i] = c; continue; }
            rang++;
            resultat[i] = rang <= aGarderDebut || rang > chiffres - aGarderFin ? c : Point;
        }
        return new string(resultat);
    }

    public static string Email(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return string.Empty;
        var arobase = email.IndexOf('@');
        if (arobase <= 0) return new string(Point, Math.Min(email.Length, 8));
        var local = email[..arobase];
        var visible = local[..Math.Min(3, Math.Max(1, local.Length - 1))];
        return visible + new string(Point, 5) + email[arobase..];
    }

    /// <summary>Masque toute adresse e-mail ou tout numéro de téléphone trouvé dans un texte libre.</summary>
    public static string Texte(string? texte)
    {
        if (string.IsNullOrEmpty(texte)) return texte ?? string.Empty;
        var r = EmailRegex().Replace(texte, m => Email(m.Value));
        return TelephoneRegex().Replace(r, m => Telephone(m.Value));
    }

    private static int IndicatifLongueur(string telephone)
    {
        var t = telephone.TrimStart();
        var n = 0;
        for (var i = 1; i < t.Length && char.IsDigit(t[i]) && n < 3; i++) n++;
        return n;
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRegex();

    // Au moins 8 chiffres, séparés éventuellement par des espaces, points ou tirets, avec un + facultatif.
    [GeneratedRegex(@"(?<![\w•])\+?\d(?:[ .\-]?\d){7,14}(?![\w•])")]
    private static partial Regex TelephoneRegex();
}
