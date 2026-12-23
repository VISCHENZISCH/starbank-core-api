namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Icônes du back-office (DESIGN.md §8 : SVG uniquement, jamais d'emoji) : contour seul, d'une épaisseur unique, sur une grille de 24.
/// Toutes partagent les mêmes règles : 3 unités de marge, rayons de 2,5, bouts arrondis, aucun aplat ni ornement.
/// Le trait suit la couleur du texte.
/// </summary>
public static class Icones
{
    private static string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    private static string Trace(string d) => $"""<path d="{d}"/>""";

    private static string Rond(double x, double y, double r) => $"""<circle cx="{N(x)}" cy="{N(y)}" r="{N(r)}"/>""";

    private static string Cadre(double x, double y, double l, double h, double r = 2.5) =>
        $"""<rect x="{N(x)}" y="{N(y)}" width="{N(l)}" height="{N(h)}" rx="{N(r)}"/>""";

    /// <summary>Point plein : ponctuation d'une icône (aide, alerte, liste).</summary>
    private static string Point(double x, double y, double r = 1) => $"""<circle cx="{N(x)}" cy="{N(y)}" r="{N(r)}" fill="currentColor" stroke="none"/>""";

    private static readonly Dictionary<string, string> Formes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Navigation
        ["accueil"] = Cadre(3.5, 3.5, 7, 9, 2) + Cadre(13.5, 3.5, 7, 5, 2) + Cadre(13.5, 11.5, 7, 9, 2) + Cadre(3.5, 15.5, 7, 5, 2),
        ["clients"] = Rond(9, 8, 3.5) + Trace("M2.75 19.5c.6-3.3 3-5.25 6.25-5.25s5.65 1.95 6.25 5.25M15.75 4.75a3.5 3.5 0 0 1 0 6.5M18 14.75c1.75.8 2.9 2.4 3.25 4.75"),
        ["comptes"] = Trace("M18.5 8V6.25A2.25 2.25 0 0 0 16.25 4H5.75a2.25 2.25 0 0 0 0 4.5H18.5a2.25 2.25 0 0 1 2.25 2.25v7A2.25 2.25 0 0 1 18.5 20H5.75a2.25 2.25 0 0 1-2.25-2.25V6.25M20.75 12.25H17a2 2 0 0 0 0 4h3.75"),
        ["epargne"] = """<ellipse cx="12" cy="6.25" rx="7.5" ry="2.75"/>""" + Trace("M4.5 6.25V12c0 1.5 3.35 2.75 7.5 2.75s7.5-1.25 7.5-2.75V6.25M4.5 12v5.75c0 1.5 3.35 2.75 7.5 2.75s7.5-1.25 7.5-2.75V12"),
        ["graphique"] = Trace("M3.5 16.75 9 11.25l4 4 7.5-7.75M15.5 7.5h5v5"),
        ["activite"] = Trace("M3 12h4l2.75-7 4.5 14L17 12h4"),
        ["globe"] = Rond(12, 12, 8.5) + Trace("M3.5 12h17") + """<ellipse cx="12" cy="12" rx="3.75" ry="8.5"/>""",
        ["nouveau-client"] = Rond(9.5, 8, 3.5) + Trace("M3.25 19.5c.6-3.3 3-5.25 6.25-5.25 1.2 0 2.3.25 3.2.75M18 14v6M15 17h6"),
        ["carte"] = Cadre(3, 5.5, 18, 13) + Trace("M3 10h18M7 14.5h3.5"),
        ["liste"] = Trace("M9 6.5h11.5M9 12h11.5M9 17.5h11.5") + Point(4.5, 6.5, 1.1) + Point(4.5, 12, 1.1) + Point(4.5, 17.5, 1.1),
        ["horloge"] = Rond(12, 12, 8.5) + Trace("M12 7.25V12l3.25 2"),
        ["balance"] = Trace("M12 4v16M8 20h8M5 7h14M5.25 7 2.75 13.25a2.7 2.7 0 0 0 5 0L5.25 7ZM18.75 7l-2.5 6.25a2.7 2.7 0 0 0 5 0L18.75 7Z"),
        ["telecharger"] = Trace("M4 15.5v2.25A2.25 2.25 0 0 0 6.25 20h11.5A2.25 2.25 0 0 0 20 17.75V15.5M12 4v11M7.5 10.75 12 15.25l4.5-4.5"),
        ["cadenas"] = Cadre(4.75, 10.5, 14.5, 10) + Trace("M8 10.5V7.75a4 4 0 0 1 8 0v2.75M12 14.5v2"),
        ["bouclier"] = Trace("M12 3.25 5 5.75v5.5c0 4.4 2.9 7.9 7 9.5 4.1-1.6 7-5.1 7-9.5v-5.5l-7-2.5ZM9 11.9l2.2 2.2L15.1 10"),
        ["reglages"] = Trace("M3.5 7h8.25M16.25 7h4.25M3.5 17h4.25M12.25 17h8.25") + Rond(14, 7, 2.25) + Rond(10, 17, 2.25),
        ["ecran"] = Cadre(3, 4.5, 18, 12) + Trace("M8.5 20h7M12 16.5V20"),
        // Actions
        ["recherche"] = Rond(11, 11, 6.5) + Trace("m20 20-4.3-4.3"),
        ["aide"] = Rond(12, 12, 8.5) + Trace("M9.6 9.5a2.45 2.45 0 0 1 4.8.7c0 1.65-2.4 2.1-2.4 3.4") + Point(12, 16.5),
        ["cloche"] = Trace("M12 2.75v1.5M6.25 10a5.75 5.75 0 0 1 11.5 0v3.2c0 .7.25 1.4.7 1.95l1 1.2a.9.9 0 0 1-.7 1.5H5.25a.9.9 0 0 1-.7-1.5l1-1.2c.45-.55.7-1.25.7-1.95V10ZM9.75 20.5c.6.5 1.4.75 2.25.75s1.65-.25 2.25-.75"),
        ["plus"] = Trace("M12 5v14M5 12h14"),
        ["fleche"] = Trace("M7.5 16.5l9-9M9.5 7.5h7v7"),
        ["fleche-bas"] = Trace("M7.5 7.5l9 9M9.5 16.5h7v-7"),
        ["chevron"] = Trace("M7 10l5 5 5-5"),
        ["retour"] = Trace("M15 6l-6 6 6 6"),
        ["suivant"] = Trace("M9 6l6 6-6 6"),
        ["actualiser"] = Trace("M19.5 12a7.5 7.5 0 0 1-12.9 5.2M4.5 12a7.5 7.5 0 0 1 12.9-5.2M17.75 3.75v3.5h-3.5M6.25 20.25v-3.5h3.5"),
        ["alerte"] = Trace("M10.3 4.75a2 2 0 0 1 3.4 0l6.9 11.75a2 2 0 0 1-1.7 3H5.1a2 2 0 0 1-1.7-3l6.9-11.75ZM12 9.25v3.75") + Point(12, 16.1),
        ["info"] = Rond(12, 12, 8.5) + Trace("M12 11.25v5") + Point(12, 7.9),
        ["oeil"] = Trace("M2.5 12s3.4-6.5 9.5-6.5 9.5 6.5 9.5 6.5-3.4 6.5-9.5 6.5S2.5 12 2.5 12Z") + Rond(12, 12, 2.75),
        ["oeil-barre"] = Trace("M10.7 5.6c.4-.07.85-.1 1.3-.1 6.1 0 9.5 6.5 9.5 6.5a13 13 0 0 1-1.7 2.4M6.6 7.1A13.4 13.4 0 0 0 2.5 12s3.4 6.5 9.5 6.5a9.4 9.4 0 0 0 5.2-1.5M9.9 9.9a3 3 0 1 0 4.2 4.2M3.5 3.5l17 17"),
        ["coche"] = Trace("M5 12.5l4.5 4.5L19 7.5"),
        ["fermer"] = Trace("M6.5 6.5l11 11M17.5 6.5l-11 11"),
        // Objets de la banque
        ["cle"] = Rond(8, 16, 4.25) + Trace("M11.1 12.9 19.75 4.25M16.25 7.75l3 3"),
        ["especes"] = Cadre(3, 6, 18, 12) + Rond(12, 12, 2.6) + Point(6.75, 12, .9) + Point(17.25, 12, .9),
        ["document"] = Trace("M13.75 3.5h-6A2.25 2.25 0 0 0 5.5 5.75v12.5a2.25 2.25 0 0 0 2.25 2.25h8.5a2.25 2.25 0 0 0 2.25-2.25V8.25L13.75 3.5ZM13.75 3.5v4.75h4.75M9 12.5h6M9 16h4"),
        ["personne"] = Rond(12, 8, 3.75) + Trace("M4.75 20c.75-3.55 3.5-5.6 7.25-5.6s6.5 2.05 7.25 5.6"),
        ["calendrier"] = Cadre(3.75, 5.25, 16.5, 15) + Trace("M3.75 10h16.5M8.25 3.25v4M15.75 3.25v4") + Point(8.25, 14) + Point(12, 14) + Point(15.75, 14),
        ["debit"] = Trace("M12 19V5M5.5 11.5 12 5l6.5 6.5"),
        ["credit"] = Trace("M12 5v14M5.5 12.5 12 19l6.5-6.5"),
        ["badge"] = Cadre(3, 5, 18, 14) + Rond(8.5, 10.5, 1.9) + Trace("M5.75 15.75c.45-1.35 1.45-2.1 2.75-2.1s2.3.75 2.75 2.1M14.5 10h3.5M14.5 14h2.25"),
        ["code-otp"] = Cadre(2.5, 7, 19, 10) + Point(7.5, 12, 1.15) + Point(12, 12, 1.15) + Point(16.5, 12, 1.15),
    };

    /// <summary>Épaisseur visée à l'écran, en pixels : une petite icône n'a pas un trait plus maigre qu'une grande.</summary>
    private const double TraitAffiche = 1.5;

    public static bool Existe(string nom) => Formes.ContainsKey(nom);

    public static string Svg(string nom, int taille = 20, double? trait = null)
    {
        if (!Formes.TryGetValue(nom, out var forme))
            throw new ArgumentException($"Icône inconnue : {nom}", nameof(nom));
        var t = N(trait ?? TraitAffiche * 24 / taille);
        return $"""<svg width="{taille}" height="{taille}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="{t}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">{forme}</svg>""";
    }
}
