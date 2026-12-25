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

    /// <summary>Forme pleine d'un seul tracé : les tracés intérieurs sont évidés.</summary>
    private static string Plein(string d) => $"""<path d="{d}" fill="currentColor" fill-rule="evenodd" stroke="none"/>""";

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
        ["graphique"] = Plein("M3.27 18.32L6.43 15.32L6.43 19.94L3.27 19.94ZM8.05 13.74L9.35 12.51L11.21 12.91L11.21 19.94L8.05 19.94ZM12.79 13.26L14.13 13.54L15.99 12L15.99 19.94L12.79 19.94ZM17.57 10.5L20.73 7.77L20.73 19.94L17.57 19.94ZM1.18 19.19L9.2 10.81L13.94 11.61L20.3 5.52L18.91 4.85L22.82 4.06L21.52 7.85L21.09 6.39L14.17 12.39L9.35 11.37Z"),
        ["activite"] = Trace("M2.75 12h3.6a1 1 0 0 0 .95-.7l2.2-6.8 5 15 2.2-6.8a1 1 0 0 1 .95-.7h3.6"),
        ["globe"] = """<g stroke-width="1.5" stroke-linecap="butt"><path d="M21.05 15.2A9.6 9.6 0 1 0 15.4 21M2.9 9H21.1M2.4 12H21.6M2.9 15.6H14.3M12 2.4V21.6M12 2.4C5.9 6.2 5.9 17.8 12 21.6M12 2.4C15.6 4.7 17.1 9.3 16.6 13.2"/><path d="M15.2 14.1 22 17.4 20.2 18.7 22 20.6 20.2 22.2 18.5 20.2 17 21.6Z"/></g>""",
        ["nouveau-client"] = Rond(10, 7.5, 4) + Trace("M13.25 14.4A9.6 9.6 0 0 0 10 13.9c-4 0-7.25 1.9-7.25 4.6 0 1.1.9 2 2 2h7.5M18 14.5v6M15 17.5h6"),
        ["carte"] = Cadre(2.75, 4.75, 18.5, 14.5, teinte: false) + Fond("M2.75 9h18.5v3.25H2.75Z") + Trace("M2.75 9h18.5M6.75 15.25h4"),
        ["liste"] = Cadre(3, 4, 4, 4, 1.4) + Cadre(3, 10, 4, 4, 1.4) + Cadre(3, 16, 4, 4, 1.4) + Trace("M11 6h10M11 12h10M11 18h10"),
        ["horloge"] = Plein("M4.33 16.68A9.6 9.6 0 1 1 8.77 20.63L9.56 19.11A7.78 7.78 0 1 0 5.73 15.4L7.68 13.64V18.69H2.2ZM15.4 5.62 13.82 12l3.83 2.98-4.62-1.22c-1.2.4-2.5-.4-2.4-1.5.1-.8 2.4-3.6 4.77-6.64Z"),
        ["balance"] = Trace("M12 3.5v17M7.75 20.5h8.5M5.25 7h13.5") + Forme("M5.25 7 2.5 13.5a2.95 2.95 0 0 0 5.5 0L5.25 7Z") + Forme("M18.75 7 16 13.5a2.95 2.95 0 0 0 5.5 0L18.75 7Z"),
        ["telecharger"] = Fond("M3.5 14.5h17v2.75a3.25 3.25 0 0 1-3.25 3.25H6.75a3.25 3.25 0 0 1-3.25-3.25Z") + Trace("M3.5 14.5v2.75a3.25 3.25 0 0 0 3.25 3.25h10.5a3.25 3.25 0 0 0 3.25-3.25V14.5M12 3.5v11.25M7.5 10.25 12 14.75l4.5-4.5"),
        ["cadenas"] = Plein("M4.4 10.1H6.42V7.25a5.58 5.58 0 0 1 11.16 0V10.1H19.6a1.1 1.1 0 0 1 1.1 1.1v10a1.1 1.1 0 0 1-1.1 1.1H4.4a1.1 1.1 0 0 1-1.1-1.1v-10a1.1 1.1 0 0 1 1.1-1.1ZM8.17 10.1H15.83V7.25a3.83 3.83 0 0 0-7.66 0ZM11.29 17.1a1.65 1.65 0 1 1 1.42 0V19.9H11.29Z"),
        // Verrouiller le poste : cadenas plein dans un bouclier.
        ["verrouiller"] = Forme("M12 2.25c2.4 1.85 5.1 2.8 8.25 3v6c0 5-3.3 8.8-8.25 10.6-4.95-1.8-8.25-5.6-8.25-10.6v-6c3.15-.2 5.85-1.15 8.25-3Z") + Trace("M9.9 11V9.4a2.1 2.1 0 0 1 4.2 0V11")
            + """<rect x="8.25" y="10.9" width="7.5" height="5.6" rx="1.4" fill="currentColor" stroke="none"/>""",
        ["bouclier"] = Forme("M12 2.75c2.2 1.7 4.7 2.6 7.5 2.75v5.75c0 4.7-3 8.3-7.5 10-4.5-1.7-7.5-5.3-7.5-10V5.5c2.8-.15 5.3-1.05 7.5-2.75Z") + Trace("M8.6 11.9 11 14.3l4.5-4.7"),
        ["reglages"] = Trace("M3 7.5h8M17 7.5h4M3 16.5h4M13 16.5h8") + Rond(14, 7.5, 3) + Rond(10, 16.5, 3),
        // Poste de travail : ordinateur portable, au trait fin.
        ["ecran"] = """<g stroke-width="1.3">""" + Forme("M4 14.6V5.2a1.5 1.5 0 0 1 1.5-1.5h13A1.5 1.5 0 0 1 20 5.2v9.4Z") + Trace("M4.1 16.9h15.8l1.9 2.7a1.1 1.1 0 0 1-.9 1.7H3.1a1.1 1.1 0 0 1-.9-1.7ZM10.2 21.3l.5-1.8h2.6l.5 1.8") + "</g>",
        // Employé : la silhouette de l'avatar des employés, derrière son poste.
        ["employe"] = Plein("M9.02 4.63C8.89 2.79 9.71 1.65 11.18 1.74C11.27 1.15 11.82 1.01 12.37 1.01C14.38 1.05 15.66 2.57 15.66 4.63C16.17 4.76 16.26 5.31 16.12 6C15.98 6.64 15.66 7.05 15.21 7.1C14.84 8.66 13.74 9.66 12.27 9.66C10.81 9.66 9.71 8.66 9.34 7.1C8.89 7.01 8.52 6.55 8.43 5.82C8.38 5.18 8.56 4.72 9.02 4.63ZM10.53 10.03C10.99 10.53 11.54 10.81 12.27 10.81C13.01 10.81 13.56 10.53 14.02 10.08C15.44 10.4 16.4 11.22 17.08 12.27C17.18 12.46 17.08 12.6 16.9 12.6L7.1 12.6C6.92 12.6 6.82 12.46 6.92 12.27C7.65 11.18 8.89 10.31 10.31 9.94C10.4 9.94 10.49 9.94 10.53 10.03ZM3.3 13.88L20.75 13.88Q21.11 13.88 21.07 14.24L19.69 20.98Q19.6 21.34 19.24 21.34L4.81 21.34Q4.44 21.34 4.35 20.98L2.98 14.24Q2.93 13.88 3.3 13.88ZM4.95 22.17L19.1 22.17Q19.6 22.21 19.6 22.67Q19.6 23.13 19.1 23.18L4.95 23.18Q4.44 23.13 4.44 22.67Q4.44 22.21 4.95 22.17ZM12 15.7L12.52 17.04L13.95 17.12L12.84 18.02L13.2 19.41L12 18.63L10.8 19.41L11.16 18.02L10.05 17.12L11.48 17.04Z"),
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
        // Objet validé (badge), action réussie (fenêtre, notification, étape faite), objet rejeté.
        ["valide"] = Plein("M12 0.8C12.94 0.8 13.37 2.58 14.45 2.87C15.52 3.16 16.79 1.83 17.6 2.3C18.41 2.77 17.89 4.53 18.68 5.32C19.47 6.11 21.23 5.59 21.7 6.4C22.17 7.21 20.84 8.48 21.13 9.55C21.42 10.63 23.2 11.06 23.2 12C23.2 12.94 21.42 13.37 21.13 14.45C20.84 15.52 22.17 16.79 21.7 17.6C21.23 18.41 19.47 17.89 18.68 18.68C17.89 19.47 18.41 21.23 17.6 21.7C16.79 22.17 15.52 20.84 14.45 21.13C13.37 21.42 12.94 23.2 12 23.2C11.06 23.2 10.63 21.42 9.55 21.13C8.48 20.84 7.21 22.17 6.4 21.7C5.59 21.23 6.11 19.47 5.32 18.68C4.53 17.89 2.77 18.41 2.3 17.6C1.83 16.79 3.16 15.52 2.87 14.45C2.58 13.37 0.8 12.94 0.8 12C0.8 11.06 2.58 10.63 2.87 9.55C3.16 8.48 1.83 7.21 2.3 6.4C2.77 5.59 4.53 6.11 5.32 5.32C6.11 4.53 5.59 2.77 6.4 2.3C7.21 1.83 8.48 3.16 9.55 2.87C10.63 2.58 11.06 0.8 12 0.8ZM7.77 13.37Q7.36 12.82 7.77 12.41L8.31 11.86Q8.86 11.45 9.4 11.86L10.7 13.16L15.28 8.59Q15.82 8.04 16.37 8.45L16.99 8.99Q17.4 9.54 16.99 10.09L11.25 15.82Q10.7 16.3 10.16 15.82Z"),
        ["succes"] = Plein("M15.78 2.22A10.5 10.5 0 1 0 22.5 12.06H20.4A8.4 8.4 0 1 1 14.28 3.84ZM6.28 11.48 7.76 10 10.92 13.1 19.9 4.3 21.38 5.78 10.92 16.06Z"),
        ["rejete"] = """<g stroke-width="2.4" stroke-linecap="butt" stroke-linejoin="miter"><rect x="3.2" y="3.2" width="17.6" height="17.6" rx="3.6"/><path d="M8.3 8.3l7.4 7.4M15.7 8.3l-7.4 7.4"/></g>""",
        ["courriel"] = Plein("M2.36 5.52Q2.6 5.29 2.91 5.29L21.16 5.29Q21.48 5.29 21.72 5.52L13.66 13.58Q12 14.69 10.42 13.58ZM1.81 6.11L7.81 12.08L1.89 18Q1.65 17.77 1.65 17.45L1.65 6.63Q1.65 6.31 1.81 6.11ZM22.27 6.11Q22.43 6.31 22.43 6.63L22.43 17.45Q22.43 17.77 22.15 18L16.23 12.08ZM8.33 12.59L9.79 14.05Q12 15.55 14.29 14.05L15.71 12.59L21.68 18.48Q21.48 18.71 21.16 18.71L2.91 18.71Q2.6 18.71 2.36 18.48Z"),
        ["fermer"] = Trace("M6 6l12 12M18 6 6 18"),
        // Objets de la banque
        // Compte coupé : une personne et un sens interdit. Mot de passe provisoire : un champ masqué et une horloge.
        ["compte-coupe"] = Rond(9.75, 7.25, 4) + Trace("M11.6 13.9a11 11 0 0 0-1.85-.15c-4 0-7.25 1.9-7.25 4.65 0 1.1.9 2 2 2h6.6") + Rond(17.5, 16.75, 4.5) + Trace("m14.4 13.65 6.2 6.2"),
        ["mdp-provisoire"] = Fond("M5.25 4.5h13.5a2.75 2.75 0 0 1 2.75 2.75v3.4a6 6 0 0 0-9.9 5.35H5.25a2.75 2.75 0 0 1-2.75-2.75v-6A2.75 2.75 0 0 1 5.25 4.5Z")
            + Trace("M10 16H5.25a2.75 2.75 0 0 1-2.75-2.75v-6A2.75 2.75 0 0 1 5.25 4.5h13.5a2.75 2.75 0 0 1 2.75 2.75v1.9") + Point(6.75, 10.25, 1.25) + Point(11, 10.25, 1.25)
            + Rond(17.5, 16.75, 4.5, false) + Trace("M17.5 14.4v2.5l1.6 1"),
        ["cle"] = Plein("M5.49 6.49L5.49 5.17Q5.6 1.08 9.85 0.97Q14.1 1.08 14.21 5.17L14.21 6.49L12.53 6.49L12.53 5.17Q12.42 2.76 9.85 2.66Q7.28 2.76 7.17 5.17L7.17 6.49ZM4.02 8.12Q4.02 7.07 5.07 7.07L14.62 7.07Q15.68 7.07 15.68 8.12L15.68 9.16Q14.1 9.9 12.53 10.01L12.53 14.99L6.07 14.99Q5.17 14.31 4.02 14.31ZM9.38 10.74Q8.75 10.43 8.85 9.85Q9.01 8.96 9.85 8.96Q10.69 8.96 10.85 9.85Q10.95 10.43 10.32 10.74L10.63 13.1L9.06 13.1ZM17.93 8.75Q19.98 10.21 22.81 10.53L22.81 13.99Q22.71 18.41 17.93 20.66Q13.21 18.41 13.1 13.99L13.1 10.53Q15.88 10.21 17.93 8.75ZM15.62 14.52Q16.09 13.79 16.62 14.21L17.62 15.1L20.4 12.42Q20.92 12 21.03 12.53L17.93 16.09Q17.56 16.52 17.2 16.09ZM1.19 17.67Q1.19 14.89 3.97 14.89Q6.33 14.89 6.75 17.36L13.37 17.36Q13.84 18.09 14.52 18.77L8.54 18.77L8.17 19.09L8.54 19.4L15.04 19.4L16.2 20.35L15.15 21.45L14.1 21.45L13.05 20.4L12.05 21.45L10.95 21.45L9.9 20.35L8.75 21.45L7.75 20.4L6.75 20.4Q6.33 22.97 3.97 22.97Q1.19 22.97 1.19 20.19ZM2.81 18.72Q2.81 17.56 3.97 17.56Q5.17 17.56 5.17 18.72L5.17 19.19Q5.17 20.35 3.97 20.35Q2.81 20.35 2.81 19.19Z"),
        ["especes"] = Cadre(2.5, 5.5, 19, 13, teinte: false) + Rond(12, 12, 3) + Point(6.5, 12, 1) + Point(17.5, 12, 1),
        ["document"] = Forme("M13.5 3H7.75A2.75 2.75 0 0 0 5 5.75v12.5A2.75 2.75 0 0 0 7.75 21h8.5A2.75 2.75 0 0 0 19 18.25V8.5L13.5 3Z") + Trace("M13.5 3v3.5a2 2 0 0 0 2 2H19M9 13h6M9 16.75h4"),
        ["personne"] = Rond(12, 7.5, 4) + Trace("M4.5 18.5c0-2.75 3.3-4.75 7.5-4.75s7.5 2 7.5 4.75c0 1.1-.9 2-2 2h-11c-1.1 0-2-.9-2-2Z"),
        ["calendrier"] = Plein("M1.52 5.2Q1.52 3.14 3.58 3.14L4.76 3.14L4.76 4.87Q4.87 6.44 6.28 6.44Q7.79 6.44 7.84 4.87L7.84 3.14L16 3.14L16 4.87Q16.1 6.44 17.51 6.44Q19.02 6.44 19.07 4.87L19.07 3.14L20.42 3.14Q22.48 3.14 22.48 5.2L22.48 17.62L18.59 22.31L3.58 22.31Q1.52 22.31 1.52 20.26ZM3.04 8.6L3.04 20.21Q3.04 20.86 3.68 20.86L16.91 20.86L16.91 18.32Q17.08 16.48 18.91 16.43L21.02 16.43L21.02 8.6ZM18.32 20.21L18.32 18.7Q18.37 17.94 19.13 17.94L20.53 17.94ZM5.41 2.5Q5.41 1.63 6.3 1.63Q7.19 1.63 7.19 2.5L7.19 4.87Q7.19 5.74 6.3 5.74Q5.41 5.74 5.41 4.87ZM16.64 2.5Q16.64 1.63 17.54 1.63Q18.43 1.63 18.43 2.5L18.43 4.87Q18.43 5.74 17.54 5.74Q16.64 5.74 16.64 4.87ZM5.3 10.6L7.03 10.6L7.03 12.32L5.3 12.32ZM9.19 10.6L10.92 10.6L10.92 12.32L9.19 12.32ZM13.13 10.6L14.86 10.6L14.86 12.32L13.13 12.32ZM17.02 10.6L18.75 10.6L18.75 12.32L17.02 12.32ZM5.3 13.89L7.03 13.89L7.03 15.62L5.3 15.62ZM9.19 13.89L10.92 13.89L10.92 15.62L9.19 15.62ZM13.13 13.89L14.86 13.89L14.86 15.62L13.13 15.62ZM17.02 13.89L18.75 13.89L18.75 15.62L17.02 15.62ZM5.3 17.24L7.03 17.24L7.03 18.97L5.3 18.97ZM9.19 17.24L10.92 17.24L10.92 18.97L9.19 18.97ZM13.13 17.24L14.86 17.24L14.86 18.97L13.13 18.97Z"),
        ["debit"] = Trace("M12 19.5v-15M5.5 11 12 4.5l6.5 6.5"),
        ["credit"] = Trace("M12 4.5v15M5.5 13l6.5 6.5 6.5-6.5"),
        ["badge"] = Cadre(2.5, 4.5, 19, 15, teinte: false) + Rond(8.5, 10.25, 2.25) + Trace("M5.25 16c.4-1.7 1.65-2.6 3.25-2.6s2.85.9 3.25 2.6M14.75 10h3.75M14.75 14h2.5"),
        ["code-otp"] = Cadre(2, 6.5, 20, 11) + Point(7.25, 12, 1.25) + Point(12, 12, 1.25) + Point(16.75, 12, 1.25),
        // Atouts de la page de connexion, en deux couleurs (classes .ico-or et .ico-or-plein) et à 64 px : la puce est dessinée sur une
        // grille de 64, un trait y fait donc exactement 2 pixels.
        ["atout-securite"] = """<g transform="scale(.375)" stroke-width="2" stroke-linecap="butt" stroke-linejoin="miter"><path d="M24 18V11L19.4 6.4M32 18V10M40 18V15L46.6 8.4M18 24H14L10.4 20.4M18 28H12L6.5 32.7M18 40H13L9.1 46.3M46 24H50L53.6 20.4M46 32H51L57.2 28.9M46 40H55L57.6 42.6M24 46V53L19.4 57.6M32 46V54L38.3 57.9M40 46V53H47M28 18V15M36 18V15M18 32H15M18 36H9M46 28H49M46 36H51M28 46V52M36 46V49M16 5a2 2 0 1 0 4 0a2 2 0 1 0-4 0M30 8a2 2 0 1 0 4 0a2 2 0 1 0-4 0M46 7a2 2 0 1 0 4 0a2 2 0 1 0-4 0M7 19a2 2 0 1 0 4 0a2 2 0 1 0-4 0M3 34a2 2 0 1 0 4 0a2 2 0 1 0-4 0M6 48a2 2 0 1 0 4 0a2 2 0 1 0-4 0M53 19a2 2 0 1 0 4 0a2 2 0 1 0-4 0M57 28a2 2 0 1 0 4 0a2 2 0 1 0-4 0M57 44a2 2 0 1 0 4 0a2 2 0 1 0-4 0M16 59a2 2 0 1 0 4 0a2 2 0 1 0-4 0M38 59a2 2 0 1 0 4 0a2 2 0 1 0-4 0M47 53a2 2 0 1 0 4 0a2 2 0 1 0-4 0"/><rect x="19" y="19" width="26" height="26" rx="4"/><path d="M27 11h2v2h-2ZM35 11h2v2h-2ZM16 17h2v2h-2ZM46 17h2v2h-2ZM16 45h2v2h-2ZM46 45h2v2h-2ZM11 31h2v2h-2ZM51 27h2v2h-2ZM53 35h2v2h-2ZM27 54h2v2h-2ZM35 51h2v2h-2Z" fill="currentColor" stroke="none"/><path class="ico-or" d="M28 29V26a4 4 0 0 1 8 0V29M28 29H36a2 2 0 0 1 2 2V39a2 2 0 0 1-2 2H28a2 2 0 0 1-2-2V31a2 2 0 0 1 2-2ZM30 34a2 2 0 1 0 4 0a2 2 0 1 0-4 0M32 36V39"/></g>""",
        ["atout-engrenage"] = """<g transform="scale(.375)" stroke-width="2" stroke-linecap="butt" stroke-linejoin="miter"><path d="M18 5H25V13M46 5H39V13M18 59H25V51M46 59H39V51M5 18V25H13M59 18V25H51M5 46V39H13M59 46V39H51"/><path d="M12 5a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM46 5a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM12 59a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM46 59a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM2 15a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM56 15a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM2 49a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM56 49a3 3 0 1 0 6 0a3 3 0 1 0-6 0ZM28.01 15.99L28.53 11.29A21 21 0 0 1 35.47 11.29L35.99 15.99A5 5 0 0 0 40.5 17.86L44.19 14.9A21 21 0 0 1 49.1 19.81L46.14 23.5A5 5 0 0 0 48.01 28.01L52.71 28.53A21 21 0 0 1 52.71 35.47L48.01 35.99A5 5 0 0 0 46.14 40.5L49.1 44.19A21 21 0 0 1 44.19 49.1L40.5 46.14A5 5 0 0 0 35.99 48.01L35.47 52.71A21 21 0 0 1 28.53 52.71L28.01 48.01A5 5 0 0 0 23.5 46.14L19.81 49.1A21 21 0 0 1 14.9 44.19L17.86 40.5A5 5 0 0 0 15.99 35.99L11.29 35.47A21 21 0 0 1 11.29 28.53L15.99 28.01A5 5 0 0 0 17.86 23.5L14.9 19.81A21 21 0 0 1 19.81 14.9L23.5 17.86A5 5 0 0 0 28.01 15.99ZM20 32a12 12 0 1 0 24 0a12 12 0 1 0-24 0Z" fill="currentColor" fill-rule="evenodd" stroke="none"/><path class="ico-or" d="M21 32a11 11 0 1 0 22 0a11 11 0 1 0-22 0"/><path class="ico-or" stroke-width="3" d="M26 32.5L30.5 37L38.5 28"/></g>""",
        ["atout-performance"] = Plein("M3.27 18.32L6.43 15.32L6.43 19.94L3.27 19.94ZM8.05 13.74L9.35 12.51L11.21 12.91L11.21 19.94L8.05 19.94ZM12.79 13.26L14.13 13.54L15.99 12L15.99 19.94L12.79 19.94ZM17.57 10.5L20.73 7.77L20.73 19.94L17.57 19.94Z") + """<path class="ico-or-plein" d="M1.18 19.19L9.2 10.81L13.94 11.61L20.3 5.52L18.91 4.85L22.82 4.06L21.52 7.85L21.09 6.39L14.17 12.39L9.35 11.37Z"/>""",
        ["atout-proximite"] = """<g stroke-width=".85">""" + Trace("M14 14l2.5 2.5a1 1 0 1 0 3-3l-3.88-3.88a3 3 0 0 0-4.24 0l-.88.88a1 1 0 1 1-3-3l2.81-2.81a5.79 5.79 0 0 1 7.06-.87l.47.28a2 2 0 0 0 1.42.25L21 4M21 3l1 11h-2")
            + """<path class="ico-or" d="M11 17l2 2a1 1 0 1 0 3-3M3 3 2 14l6.5 6.5a1 1 0 1 0 3-3M3 4h8"/></g>""",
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
