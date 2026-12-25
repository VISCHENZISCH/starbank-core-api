namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Icônes du back-office (DESIGN.md §8 : SVG uniquement, jamais d'emoji), en deux tons sur une grille de 24 : un contour net,
/// et la forme principale teintée à 20 % de la même couleur. Angles de 3,25, bouts arrondis. Tout suit la couleur du texte.
/// </summary>
public static class Icones
{
    private const string Teinte = " fill=\"currentColor\" fill-opacity=\".2\"";

    private static string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    private static string Trace(string d) => $"""<path d="{d}"/>""";

    /// <summary>Forme principale : contour et teinte.</summary>
    private static string Forme(string d) => $"""<path d="{d}"{Teinte}/>""";

    /// <summary>Teinte seule, sans contour.</summary>
    private static string Fond(string d) => $"""<path d="{d}"{Teinte} stroke="none"/>""";

    private static string Rond(double x, double y, double r, bool teinte = true) => $"""<circle cx="{N(x)}" cy="{N(y)}" r="{N(r)}"{(teinte ? Teinte : "")}/>""";

    private static string Cadre(double x, double y, double l, double h, double r = 3.25, bool teinte = true) =>
        $"""<rect x="{N(x)}" y="{N(y)}" width="{N(l)}" height="{N(h)}" rx="{N(r)}"{(teinte ? Teinte : "")}/>""";

    /// <summary>Point plein : ponctuation d'une icône (aide, alerte, calendrier).</summary>
    private static string Point(double x, double y, double r = 1.1) => $"""<circle cx="{N(x)}" cy="{N(y)}" r="{N(r)}" fill="currentColor" stroke="none"/>""";

    private static string Chrono()
    {
        const double cx = 11.4, cy = 12, rayon = 10;
        // Angle en degrés depuis midi, dans le sens des aiguilles.
        static string P(double angle, double r) =>
            FormattableString.Invariant($"{cx + r * Math.Sin(angle * Math.PI / 180):0.###} {cy - r * Math.Cos(angle * Math.PI / 180):0.###}");
        var tirets = string.Concat(Enumerable.Range(0, 18).Select(i => 11.4 - i * 11.4).Select(a => $"M{P(a, rayon - .75)}L{P(a, rayon + .75)}"));
        return $"""<g stroke-linecap="butt"><path d="{tirets}" stroke-width=".62"/><path d="M{P(23, rayon)}A{N(rayon)} {N(rayon)} 0 0 1 {P(116, rayon)}" stroke-width="1.25"/>"""
            + $"""<path d="M{P(240, 4.7)}L{N(cx)} {N(cy)}V6" stroke-width=".72"/><path d="M17.95 13.1 23.55 17.8 16.7 20.3Z" fill="currentColor" stroke="none"/></g>""" + Point(cx, cy);
    }

    private static readonly Dictionary<string, string> Formes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Navigation
        ["accueil"] = Cadre(3, 3, 7.75, 7.75, 2.5) + Cadre(13.25, 3, 7.75, 7.75, 2.5, false) + Cadre(3, 13.25, 7.75, 7.75, 2.5, false) + Rond(17.1, 17.1, 3.9),
        ["clients"] = Rond(9, 7.5, 3.75) + Trace("M2.75 18.4c0-2.6 2.8-4.4 6.25-4.4s6.25 1.8 6.25 4.4c0 1-.8 1.85-1.8 1.85h-8.9c-1 0-1.8-.85-1.8-1.85ZM15.5 4a3.75 3.75 0 0 1 0 7M18 14.4c2 .7 3.25 2.15 3.25 4 0 1-.75 1.85-1.75 1.85h-.75"),
        ["comptes"] = Trace("M3 11V6.75A2.75 2.75 0 0 1 5.75 4h9.5A2.25 2.25 0 0 1 17.5 6.25V7.5") + Cadre(3, 7.5, 18, 13) + Trace("M21 12h-3.75a2 2 0 0 0 0 4H21"),
        ["epargne"] = $"""<ellipse cx="12" cy="6" rx="8" ry="3"{Teinte}/>""" + Trace("M4 6v6c0 1.65 3.6 3 8 3s8-1.35 8-3V6M4 12v6c0 1.65 3.6 3 8 3s8-1.35 8-3v-6"),
        ["graphique"] = Fond("M3 16.5l5.3-5.3a1.5 1.5 0 0 1 2.1 0l2.9 2.9a1.5 1.5 0 0 0 2.1 0L21 8.5V20.5H3Z") + Trace("M3 16.5l5.3-5.3a1.5 1.5 0 0 1 2.1 0l2.9 2.9a1.5 1.5 0 0 0 2.1 0L21 8.25M15.75 7.75H21V13"),
        ["activite"] = Trace("M2.75 12h3.6a1 1 0 0 0 .95-.7l2.2-6.8 5 15 2.2-6.8a1 1 0 0 1 .95-.7h3.6"),
        ["globe"] = Rond(12, 12, 9) + Trace("M3 12h18") + """<ellipse cx="12" cy="12" rx="4" ry="9"/>""",
        ["nouveau-client"] = Rond(10, 7.5, 4) + Trace("M13.25 14.4A9.6 9.6 0 0 0 10 13.9c-4 0-7.25 1.9-7.25 4.6 0 1.1.9 2 2 2h7.5M18 14.5v6M15 17.5h6"),
        ["carte"] = Cadre(2.75, 4.75, 18.5, 14.5, teinte: false) + Fond("M2.75 9h18.5v3.25H2.75Z") + Trace("M2.75 9h18.5M6.75 15.25h4"),
        ["liste"] = Cadre(3, 4, 4, 4, 1.4) + Cadre(3, 10, 4, 4, 1.4) + Cadre(3, 16, 4, 4, 1.4) + Trace("M11 6h10M11 12h10M11 18h10"),
        ["horloge"] = Rond(12, 12, 9) + Trace("M12 7v5l3.4 2"),
        ["balance"] = Trace("M12 3.5v17M7.75 20.5h8.5M5.25 7h13.5") + Forme("M5.25 7 2.5 13.5a2.95 2.95 0 0 0 5.5 0L5.25 7Z") + Forme("M18.75 7 16 13.5a2.95 2.95 0 0 0 5.5 0L18.75 7Z"),
        ["telecharger"] = Fond("M3.5 14.5h17v2.75a3.25 3.25 0 0 1-3.25 3.25H6.75a3.25 3.25 0 0 1-3.25-3.25Z") + Trace("M3.5 14.5v2.75a3.25 3.25 0 0 0 3.25 3.25h10.5a3.25 3.25 0 0 0 3.25-3.25V14.5M12 3.5v11.25M7.5 10.25 12 14.75l4.5-4.5"),
        ["cadenas"] = Cadre(4, 10, 16, 11) + Trace("M7.5 10V7.5a4.5 4.5 0 0 1 9 0V10M12 14.25v2.5"),
        // Verrouiller le poste : cadenas plein dans un bouclier.
        ["verrouiller"] = Forme("M12 2.25c2.4 1.85 5.1 2.8 8.25 3v6c0 5-3.3 8.8-8.25 10.6-4.95-1.8-8.25-5.6-8.25-10.6v-6c3.15-.2 5.85-1.15 8.25-3Z") + Trace("M9.9 11V9.4a2.1 2.1 0 0 1 4.2 0V11")
            + """<rect x="8.25" y="10.9" width="7.5" height="5.6" rx="1.4" fill="currentColor" stroke="none"/>""",
        ["bouclier"] = Forme("M12 2.75c2.2 1.7 4.7 2.6 7.5 2.75v5.75c0 4.7-3 8.3-7.5 10-4.5-1.7-7.5-5.3-7.5-10V5.5c2.8-.15 5.3-1.05 7.5-2.75Z") + Trace("M8.6 11.9 11 14.3l4.5-4.7"),
        ["reglages"] = Trace("M3 7.5h8M17 7.5h4M3 16.5h4M13 16.5h8") + Rond(14, 7.5, 3) + Rond(10, 16.5, 3),
        // Poste de travail : ordinateur portable, au trait fin.
        ["ecran"] = """<g stroke-width="1.3">""" + Forme("M4 14.6V5.2a1.5 1.5 0 0 1 1.5-1.5h13A1.5 1.5 0 0 1 20 5.2v9.4Z") + Trace("M4.1 16.9h15.8l1.9 2.7a1.1 1.1 0 0 1-.9 1.7H3.1a1.1 1.1 0 0 1-.9-1.7ZM10.2 21.3l.5-1.8h2.6l.5 1.8") + "</g>",
        // Employé : une personne devant son poste.
        ["employe"] = """<g stroke-width="1.5">""" + Rond(12, 5.6, 3.6, false) + Trace("M6.3 12.1c.6-1.2 1.5-2.1 2.7-2.6M17.7 12.1c-.6-1.2-1.5-2.1-2.7-2.6M5.8 22h12.4") + Forme("M4 12.3h16l-1.3 6.7H5.3Z") + "</g>",
        // Actions
        ["recherche"] = Rond(10.75, 10.75, 7, false) + Trace("m21 21-5.25-5.25"),
        // Aide : une question dans une bulle.
        ["aide"] = Forme("M6.75 3h10.5A3.75 3.75 0 0 1 21 6.75v7.5A3.75 3.75 0 0 1 17.25 18H13l-4.4 3.5a.7.7 0 0 1-1.1-.55V18h-.75A3.75 3.75 0 0 1 3 14.25v-7.5A3.75 3.75 0 0 1 6.75 3Z") + Trace("M9.75 8.4a2.3 2.3 0 0 1 4.5.6c0 1.5-2.25 1.75-2.25 3") + Point(12, 14.6),
        // Notifications : cloche au trait, posée sur sa barre, battant dessous. Le point rouge est ajouté par la page. À 28 px, la barre tombe sur la grille.
        ["cloche"] = """<g stroke-width="1.714"><path d="M4.5 17.7c1.9-1 1.5-4.2 1.95-7.2C6.9 7 8.9 4.6 12 4.6s5.1 2.4 5.55 5.9c.45 3 .05 6.2 1.95 7.2M9.4 18.4v.2a2.6 2.6 0 0 0 5.2 0v-.2"/><path d="M2 18h20" stroke-linecap="butt"/></g>""",
        // Temps qui passe : cadran en tirets, dernier tiers en flèche, deux aiguilles. À partir de 40 px.
        ["chrono"] = Chrono(),
        ["plus"] = Trace("M12 5v14M5 12h14"),
        ["fleche"] = Trace("M7 17 17 7M8.5 7H17v8.5"),
        ["fleche-bas"] = Trace("M7 7l10 10M17 8.5V17H8.5"),
        ["chevron"] = Trace("M6.5 9.5 12 15l5.5-5.5"),
        ["retour"] = Trace("M14.75 5.5 8.25 12l6.5 6.5"),
        ["suivant"] = Trace("M9.25 5.5l6.5 6.5-6.5 6.5"),
        ["actualiser"] = Trace("M20.5 12a8.5 8.5 0 0 1-14.75 5.75L3.5 15.5M3.5 12a8.5 8.5 0 0 1 14.75-5.75L20.5 8.5M20.5 3.75V8.5h-4.75M3.5 20.25V15.5h4.75"),
        ["alerte"] = Forme("M9.9 4.3a2.4 2.4 0 0 1 4.2 0l7.1 12.4a2.4 2.4 0 0 1-2.1 3.6H4.9a2.4 2.4 0 0 1-2.1-3.6L9.9 4.3Z") + Trace("M12 9v4.25") + Point(12, 16.6),
        ["info"] = Rond(12, 12, 9) + Trace("M12 11.25v5.25") + Point(12, 7.6),
        ["oeil"] = Trace("M2.25 12S5.75 5.25 12 5.25 21.75 12 21.75 12 18.25 18.75 12 18.75 2.25 12 2.25 12Z") + Rond(12, 12, 3),
        ["oeil-barre"] = Trace("M10.7 5.35c.4-.07.85-.1 1.3-.1 6.25 0 9.75 6.75 9.75 6.75a13.4 13.4 0 0 1-1.8 2.55M6.5 6.95A13.8 13.8 0 0 0 2.25 12S5.75 18.75 12 18.75a9.7 9.7 0 0 0 5.4-1.6M9.9 9.9a3 3 0 1 0 4.2 4.2M3.5 3.5l17 17"),
        ["coche"] = Trace("M4.75 12.75 9.5 17.5 19.5 7"),
        ["fermer"] = Trace("M6 6l12 12M18 6 6 18"),
        // Objets de la banque
        // Compte coupé : une personne et un sens interdit. Mot de passe provisoire : un champ masqué et une horloge.
        ["compte-coupe"] = Rond(9.75, 7.25, 4) + Trace("M11.6 13.9a11 11 0 0 0-1.85-.15c-4 0-7.25 1.9-7.25 4.65 0 1.1.9 2 2 2h6.6") + Rond(17.5, 16.75, 4.5) + Trace("m14.4 13.65 6.2 6.2"),
        ["mdp-provisoire"] = Fond("M5.25 4.5h13.5a2.75 2.75 0 0 1 2.75 2.75v3.4a6 6 0 0 0-9.9 5.35H5.25a2.75 2.75 0 0 1-2.75-2.75v-6A2.75 2.75 0 0 1 5.25 4.5Z")
            + Trace("M10 16H5.25a2.75 2.75 0 0 1-2.75-2.75v-6A2.75 2.75 0 0 1 5.25 4.5h13.5a2.75 2.75 0 0 1 2.75 2.75v1.9") + Point(6.75, 10.25, 1.25) + Point(11, 10.25, 1.25)
            + Rond(17.5, 16.75, 4.5, false) + Trace("M17.5 14.4v2.5l1.6 1"),
        ["cle"] = Rond(8, 16, 4.75) + Trace("M11.4 12.6 20.5 3.5M16 8l3.25 3.25"),
        ["especes"] = Cadre(2.5, 5.5, 19, 13, teinte: false) + Rond(12, 12, 3) + Point(6.5, 12, 1) + Point(17.5, 12, 1),
        ["document"] = Forme("M13.5 3H7.75A2.75 2.75 0 0 0 5 5.75v12.5A2.75 2.75 0 0 0 7.75 21h8.5A2.75 2.75 0 0 0 19 18.25V8.5L13.5 3Z") + Trace("M13.5 3v3.5a2 2 0 0 0 2 2H19M9 13h6M9 16.75h4"),
        ["personne"] = Rond(12, 7.5, 4) + Trace("M4.5 18.5c0-2.75 3.3-4.75 7.5-4.75s7.5 2 7.5 4.75c0 1.1-.9 2-2 2h-11c-1.1 0-2-.9-2-2Z"),
        ["calendrier"] = Cadre(3, 4.75, 18, 16.25, teinte: false) + Fond("M3 9.75V8a3.25 3.25 0 0 1 3.25-3.25h11.5A3.25 3.25 0 0 1 21 8v1.75Z") + Trace("M3 9.75h18M8 2.75v4M16 2.75v4") + Point(8, 14.25) + Point(12, 14.25) + Point(16, 14.25),
        ["debit"] = Trace("M12 19.5v-15M5.5 11 12 4.5l6.5 6.5"),
        ["credit"] = Trace("M12 4.5v15M5.5 13l6.5 6.5 6.5-6.5"),
        ["badge"] = Cadre(2.5, 4.5, 19, 15, teinte: false) + Rond(8.5, 10.25, 2.25) + Trace("M5.25 16c.4-1.7 1.65-2.6 3.25-2.6s2.85.9 3.25 2.6M14.75 10h3.75M14.75 14h2.5"),
        ["code-otp"] = Cadre(2, 6.5, 20, 11) + Point(7.25, 12, 1.25) + Point(12, 12, 1.25) + Point(16.75, 12, 1.25),
        ["poignee-de-main"] = Trace("M11 17l2 2a1 1 0 1 0 3-3M14 14l2.5 2.5a1 1 0 1 0 3-3l-3.88-3.88a3 3 0 0 0-4.24 0l-.88.88a1 1 0 1 1-3-3l2.81-2.81a5.79 5.79 0 0 1 7.06-.87l.47.28a2 2 0 0 0 1.42.25L21 4M21 3l1 11h-2M3 3 2 14l6.5 6.5a1 1 0 1 0 3-3M3 4h8"),
    };

    /// <summary>Épaisseur visée à l'écran, en pixels : une petite icône n'a pas un trait plus maigre qu'une grande.</summary>
    private const double TraitAffiche = 1.6;

    public static bool Existe(string nom) => Formes.ContainsKey(nom);

    public static string Svg(string nom, int taille = 20, double? trait = null)
    {
        if (!Formes.TryGetValue(nom, out var forme))
            throw new ArgumentException($"Icône inconnue : {nom}", nameof(nom));
        var t = N(trait ?? TraitAffiche * 24 / taille);
        return $"""<svg width="{taille}" height="{taille}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="{t}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">{forme}</svg>""";
    }
}
