using System.Globalization;
using System.Security.Cryptography;

namespace StarBank.BackOffice.Commun.Formatage;

/// <summary>
/// Mise en forme française des montants et des dates, commune à tous les modules
/// (indépendante de la culture du serveur ; dates à l'heure de l'agence).
/// </summary>
public static class Format
{
    /// <summary>Heure de l'agence (Bénin, UTC+1 toute l'année).</summary>
    public static readonly TimeSpan HeureAgence = TimeSpan.FromHours(1);

    /// <summary>Virgule décimale, espace insécable entre milliers, vrai signe moins.</summary>
    public static readonly NumberFormatInfo Nombres = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = " ",
        NumberGroupSizes = [3],
        NegativeSign = "−",
    };

    public static readonly IReadOnlyList<string> Mois =
        ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];

    public static readonly IReadOnlyList<string> MoisCourts =
        ["Janv.", "Févr.", "Mars", "Avr.", "Mai", "Juin", "Juil.", "Août", "Sept.", "Oct.", "Nov.", "Déc."];

    /// <summary>412 800 000 → « 412,8 M ».</summary>
    public static string Millions(decimal montant) => (montant / 1_000_000m).ToString("#,0.0", Nombres) + " M";

    /// <summary>150 000 → « 150 000 F » (espace insécable).</summary>
    public static string Francs(decimal montant) => montant.ToString("#,0", Nombres) + " F";

    /// <summary>Montant saisi : « 50 000 », « 50000 F » → 50 000 ; null si illisible (décimales, lettres, vide).</summary>
    public static decimal? LireFrancs(string? saisie)
    {
        if (string.IsNullOrWhiteSpace(saisie)) return null;
        var t = new string(saisie.Where(c => !char.IsWhiteSpace(c)).ToArray()); // espaces insécables comprises
        if (t.EndsWith('F') || t.EndsWith('f')) t = t[..^1];
        return t.Length is 0 or > 12 || !t.All(char.IsAsciiDigit) ? null : decimal.Parse(t, CultureInfo.InvariantCulture);
    }

    /// <summary>Première lettre en minuscule, le reste intact : « Manquant de 5 000 F » → « manquant de 5 000 F ».</summary>
    public static string EnPhrase(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    /// <summary>248 → « 248 », 1500 → « 1 500 ».</summary>
    public static string Entier(int n) => n.ToString("#,0", Nombres);

    /// <summary>4,2 → « +4,2 % », −1,3 → « −1,3 % ».</summary>
    public static string Pourcentage(decimal v) => (v < 0 ? "−" : "+") + Math.Abs(v).ToString("0.0", Nombres) + " %";

    public static DateTimeOffset EnAgence(DateTimeOffset d) => d.ToOffset(HeureAgence);

    /// <summary>« 15 décembre 2026, 17:49 », à l'heure de l'agence.</summary>
    public static string DateHeure(DateTimeOffset d)
    {
        var l = EnAgence(d);
        return $"{l.Day} {Mois[l.Month - 1]} {l.Year}, {l:HH\\:mm}";
    }

    /// <summary>« aujourd'hui, 08:02 » ou « 14 décembre 2026, 18:10 ».</summary>
    public static string Quand(DateTimeOffset d, DateTimeOffset maintenant)
    {
        var l = EnAgence(d);
        return l.Date == EnAgence(maintenant).Date ? $"aujourd'hui, {l:HH\\:mm}" : DateHeure(d);
    }

    /// <summary>« Aujourd'hui · 13:02 », « Hier · 16:40 », « 08/12 · 09:12 », « 28/11/2025 · 08:47 ».</summary>
    public static string JourEtHeure(DateTimeOffset d, DateTimeOffset maintenant)
    {
        var l = EnAgence(d);
        var jour = EnAgence(maintenant).Date;
        var heure = l.ToString("HH\\:mm", CultureInfo.InvariantCulture);
        if (l.Date == jour) return $"Aujourd'hui · {heure}";
        if (l.Date == jour.AddDays(-1)) return $"Hier · {heure}";
        var date = l.Year == jour.Year
            ? l.ToString("dd'/'MM", CultureInfo.InvariantCulture)
            : l.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);
        return $"{date} · {heure}";
    }

    /// <summary>« INC-7F3A-21 » : référence d'incident courte, montrée à l'employé et écrite dans le journal.</summary>
    public static string ReferenceIncident() =>
        $"INC-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2))}-{RandomNumberGenerator.GetInt32(10, 100)}";
}
