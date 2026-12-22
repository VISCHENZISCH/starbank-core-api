namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Icônes sur mesure du back-office (DESIGN.md §8 : SVG uniquement, jamais d'emoji), dans le style du site StarBank :
/// trait arrondi d'environ 1,6 px à l'écran quelle que soit la taille, plus un accent plein, éclat d'étoile ou point (classe <c>ic-a</c>).
/// Le trait suit la couleur du texte ; la feuille de style donne l'or à l'accent (variable <c>--sb-ic-accent</c>).
/// </summary>
public static class Icones
{
    private static string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    private static string Trace(string d) => $"""<path d="{d}"/>""";

    private static string Accent(string d) => $"""<path class="ic-a" d="{d}" fill="currentColor" stroke="none"/>""";

    /// <summary>Éclat à quatre branches : l'étoile de la marque, en petit.</summary>
    private static string Eclat(double x, double y, double r) => Accent(
        $"M{N(x)} {N(y - r)}Q{N(x)} {N(y)} {N(x + r)} {N(y)}Q{N(x)} {N(y)} {N(x)} {N(y + r)}Q{N(x)} {N(y)} {N(x - r)} {N(y)}Q{N(x)} {N(y)} {N(x)} {N(y - r)}Z");

    /// <summary>Point plein : l'astre en orbite du logo.</summary>
    private static string Point(double x, double y, double r) => Accent(
        $"M{N(x - r)} {N(y)}a{N(r)} {N(r)} 0 1 0 {N(r * 2)} 0a{N(r)} {N(r)} 0 1 0 {N(-r * 2)} 0Z");

    private const string Cercle = "M12 20.5a8.5 8.5 0 1 0 0-17 8.5 8.5 0 0 0 0 17Z";

    private static readonly Dictionary<string, string> Formes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["accueil"] = Trace("M4 11 12 4.5l8 6.5M6.25 9.5V20h11.5V9.5") + Eclat(12, 14.75, 2.9),
        ["clients"] = Trace("M9 11.25a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7ZM2.75 19.5c.75-3.4 3.1-5.25 6.25-5.25s5.5 1.85 6.25 5.25M15.25 4.6a3.5 3.5 0 0 1 0 6.3") + Eclat(19, 16, 2.8),
        ["comptes"] = Trace("M17 5.5H6.5a2.5 2.5 0 0 0 0 5h13v8a1.5 1.5 0 0 1-1.5 1.5H6.5A2.5 2.5 0 0 1 4 17.5V8M17 5.5v5") + Point(16, 15.25, 1.6),
        ["epargne"] = Trace("M8.5 4h7M8 7h8l-.8 2.4c1.9 1.2 2.8 3 2.8 4.9 0 3.4-2.7 5.7-6 5.7s-6-2.3-6-5.7c0-1.9.9-3.7 2.8-4.9L8 7Z") + Eclat(12, 14.25, 2.8),
        ["graphique"] = Trace("M4 19.5h16M5.5 15.5l4-4.5 3.5 3 4.6-5.4") + Point(18.75, 7.25, 1.8),
        ["globe"] = Trace(Cercle + "M3.5 12h17M12 3.5c2.2 2.3 3.4 5.2 3.4 8.5s-1.2 6.2-3.4 8.5c-2.2-2.3-3.4-5.2-3.4-8.5s1.2-6.2 3.4-8.5Z") + Point(12, 12, 1.7),
        ["nouveau-client"] = Trace("M9.5 11.5a3.75 3.75 0 1 0 0-7.5 3.75 3.75 0 0 0 0 7.5ZM2.75 20c.85-3.7 3.4-5.6 6.75-5.6 1.2 0 2.3.25 3.25.7M17.75 14v6M14.75 17h6") + Point(19.5, 6.5, 1.6),
        ["carte"] = Trace("M5.5 5.5h13a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2v-9a2 2 0 0 1 2-2ZM3.5 9.5h17M6.5 14.5h4") + Eclat(16.5, 14.5, 2.2),
        ["liste"] = Trace("M9.5 6.5H20M9.5 12H20M9.5 17.5h6.5") + Point(5, 6.5, 1.5) + Point(5, 12, 1.5) + Point(5, 17.5, 1.5),
        ["horloge"] = Trace(Cercle + "M12 7.25V12l3.1 2") + Point(12, 12, 1.4),
        ["balance"] = Trace("M12 6.5v13.75M7.5 20.25h9M5 7.75h14M5.25 7.75 2.75 14a2.6 2.6 0 0 0 5 0L5.25 7.75ZM18.75 7.75 16.25 14a2.6 2.6 0 0 0 5 0l-2.5-6.25Z") + Point(12, 4.75, 1.7),
        ["telecharger"] = Trace("M4.5 15.5v2.75c0 .97.78 1.75 1.75 1.75h11.5c.97 0 1.75-.78 1.75-1.75V15.5M12 4v10.5M7.75 10.25 12 14.5l4.25-4.25"),
        ["cadenas"] = Trace("M8.75 10.5V8.5a3.25 3.25 0 0 1 6.5 0v2M7 10.5h10a1.75 1.75 0 0 1 1.75 1.75v6A1.75 1.75 0 0 1 17 20H7a1.75 1.75 0 0 1-1.75-1.75v-6A1.75 1.75 0 0 1 7 10.5Z") + Accent("M12 13.4a1.3 1.3 0 0 1 .65 2.43v1.67h-1.3v-1.67A1.3 1.3 0 0 1 12 13.4Z"),
        ["bouclier"] = Trace("M12 3.25 5 6v5.25c0 4.4 2.9 7.9 7 9.5 4.1-1.6 7-5.1 7-9.5V6l-7-2.75Z") + Eclat(12, 11.75, 3.4),
        ["recherche"] = Trace("M11 17.5a6.5 6.5 0 1 0 0-13 6.5 6.5 0 0 0 0 13ZM20 20l-4.3-4.3"),
        ["aide"] = Trace(Cercle + "M9.6 9.5a2.45 2.45 0 0 1 4.8.7c0 1.65-2.4 2.1-2.4 3.6") + Point(12, 16.6, 1.15),
        ["cloche"] = Trace("M6.5 16.25V11a5.5 5.5 0 0 1 11 0v5.25L19 18H5l1.5-1.75ZM10.25 20.5a2 2 0 0 0 3.5 0") + Point(17.5, 6, 2.1),
        ["plus"] = Trace("M12 5v14M5 12h14"),
        ["fleche"] = Trace("M7.5 16.5l9-9M9.5 7.5h7v7"),
        ["retour"] = Trace("M15 6l-6 6 6 6"),
        ["suivant"] = Trace("M9 6l6 6-6 6"),
        ["actualiser"] = Trace("M19.5 12a7.5 7.5 0 0 1-12.9 5.2M4.5 12a7.5 7.5 0 0 1 12.9-5.2M17.75 3.75v3.5h-3.5M6.25 20.25v-3.5h3.5"),
        ["alerte"] = Trace("M10.3 4.6a2 2 0 0 1 3.4 0l6.9 11.9a2 2 0 0 1-1.7 3H5.1a2 2 0 0 1-1.7-3L10.3 4.6ZM12 9.25v3.5") + Point(12, 16.1, 1.25),
        ["info"] = Trace(Cercle + "M12 11.25v5") + Point(12, 7.9, 1.25),
        ["oeil"] = Trace("M2.5 12s3.4-6.5 9.5-6.5 9.5 6.5 9.5 6.5-3.4 6.5-9.5 6.5S2.5 12 2.5 12Z") + Point(12, 12, 2.6),
        ["oeil-barre"] = Trace("M10.7 5.6c.4-.07.85-.1 1.3-.1 6.1 0 9.5 6.5 9.5 6.5a13 13 0 0 1-1.7 2.4M6.6 7.1A13.4 13.4 0 0 0 2.5 12s3.4 6.5 9.5 6.5a9.4 9.4 0 0 0 5.2-1.5M9.9 9.9a3 3 0 1 0 4.2 4.2M3.5 3.5l17 17"),
        ["coche"] = Trace("M5 12.5l4.5 4.5L19 7.5"),
        ["fermer"] = Trace("M6.5 6.5l11 11M17.5 6.5l-11 11"),
        // Demandes d'accès en ligne.
        ["cle"] = Trace("M8 19.75a4.25 4.25 0 1 0 0-8.5 4.25 4.25 0 0 0 0 8.5ZM11 12.5l8.25-8.25M16.5 7l2.5 2.5") + Point(8, 15.5, 1.5),
        // Dépôt à confirmer : billet.
        ["especes"] = Trace("M5 6.5h14A1.75 1.75 0 0 1 20.75 8.25v7.5A1.75 1.75 0 0 1 19 17.5H5a1.75 1.75 0 0 1-1.75-1.75v-7.5A1.75 1.75 0 0 1 5 6.5ZM6.25 9.75v4.5M17.75 9.75v4.5") + Eclat(12, 12, 3.2),
        // Pièce d'identité expirée : document au coin plié.
        ["document"] = Trace("M13.75 3.5h-6.5c-.97 0-1.75.78-1.75 1.75v13.5c0 .97.78 1.75 1.75 1.75h9.5c.97 0 1.75-.78 1.75-1.75V8.25L13.75 3.5ZM13.75 3.5v4.75h4.75M8.75 12h5") + Eclat(14.5, 16, 2.3),
        ["personne"] = Trace("M12 11.5a3.75 3.75 0 1 0 0-7.5 3.75 3.75 0 0 0 0 7.5ZM4.75 20c.9-3.7 3.7-5.6 7.25-5.6 1.5 0 2.9.35 4 1") + Eclat(18.5, 18, 2.8),
        // Rendez-vous.
        ["calendrier"] = Trace("M6.5 5.25h11a2.75 2.75 0 0 1 2.75 2.75v9.75a2.75 2.75 0 0 1-2.75 2.75h-11a2.75 2.75 0 0 1-2.75-2.75V8A2.75 2.75 0 0 1 6.5 5.25ZM3.75 10h16.5M8 3.25V7M16 3.25V7") + Eclat(12, 15.25, 2.7),
        ["debit"] = Trace("M12 19V5M5.5 11.5 12 5l6.5 6.5"),
        ["credit"] = Trace("M12 5v14M5.5 12.5 12 19l6.5-6.5"),
        // Carte d'employé (étape « Identifiants »).
        ["badge"] = Trace("M5.5 5h13a3 3 0 0 1 3 3v8a3 3 0 0 1-3 3h-13a3 3 0 0 1-3-3V8a3 3 0 0 1 3-3ZM5.6 15.8c.6-1.5 1.7-2.3 2.9-2.3s2.3.8 2.9 2.3M14.5 10h4M14.5 13.5h2.6") + Point(8.5, 10.4, 1.8),
        // Code à usage unique : champ et trois points (étape « Code »).
        ["code-otp"] = Trace("M5.5 6.5h13a3 3 0 0 1 3 3v5a3 3 0 0 1-3 3h-13a3 3 0 0 1-3-3v-5a3 3 0 0 1 3-3Z") + Point(8, 12, 1.3) + Point(12, 12, 1.3) + Point(16, 12, 1.3),
    };

    /// <summary>Épaisseur visée à l'écran, en pixels : une petite icône n'a pas un trait plus maigre qu'une grande.</summary>
    private const double TraitAffiche = 1.6;

    public static bool Existe(string nom) => Formes.ContainsKey(nom);

    public static string Svg(string nom, int taille = 20, double? trait = null)
    {
        if (!Formes.TryGetValue(nom, out var forme))
            throw new ArgumentException($"Icône inconnue : {nom}", nameof(nom));
        var t = N(trait ?? TraitAffiche * 24 / taille);
        return $"""<svg width="{taille}" height="{taille}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="{t}" stroke-linecap="round" stroke-linejoin="round" shape-rendering="geometricPrecision" aria-hidden="true">{forme}</svg>""";
    }
}
