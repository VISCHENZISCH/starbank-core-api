namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Icônes sur mesure du back-office (DESIGN.md §8 : SVG uniquement, jamais d'emoji).
/// Style : trait fin et arrondi de 1,75 sur une grille de 24, avec un aplat « duotone » discret
/// (classe <c>ic-d</c>, même couleur à 22 % d'opacité). Trait et aplat suivent la couleur du texte
/// (currentColor) : aucune couleur en dur dans les vues ; la feuille de style peut renforcer l'aplat.
/// </summary>
public static class Icones
{
    /// <summary>Attributs de l'aplat duotone.</summary>
    private const string D = """class="ic-d" fill="currentColor" stroke="none" opacity=".22" """;

    /// <summary>Petit point plein (puces, chiffres d'un calendrier).</summary>
    private const string Point = """stroke-width="2.4" """;

    private static readonly Dictionary<string, string> Formes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Tableau de bord : quatre tuiles, la grande pleine.
        ["accueil"] = $"""<rect {D}x="3.5" y="3.5" width="7" height="9" rx="2"/><rect x="3.5" y="3.5" width="7" height="9" rx="2"/><rect x="13.5" y="3.5" width="7" height="5" rx="2"/><rect x="13.5" y="11.5" width="7" height="9" rx="2"/><rect x="3.5" y="15.5" width="7" height="5" rx="2"/>""",
        ["clients"] = $"""<circle {D}cx="9" cy="8" r="3.5"/><circle cx="9" cy="8" r="3.5"/><path d="M2.75 19.5c.75-3.3 3.1-5.25 6.25-5.25s5.5 1.95 6.25 5.25"/><path d="M15.25 4.6a3.5 3.5 0 0 1 0 6.8M17.6 14.6c1.9.7 3.15 2.4 3.6 4.9"/>""",
        // Comptes : portefeuille et sa poche.
        ["comptes"] = $"""<path d="M18.5 7V5.75A1.75 1.75 0 0 0 16.75 4H6a2.5 2.5 0 0 0 0 5h12.75c.97 0 1.75.78 1.75 1.75v7.5c0 .97-.78 1.75-1.75 1.75H6a2.5 2.5 0 0 1-2.5-2.5v-11"/><path {D}d="M16 12h4.5v5H16a2.5 2.5 0 0 1 0-5z"/><path d="M16 12h4.5v5H16a2.5 2.5 0 0 1 0-5z"/><path {Point}d="M16.25 14.5h.01"/>""",
        ["globe"] = $"""<circle {D}cx="12" cy="12" r="8.75"/><circle cx="12" cy="12" r="8.75"/><path d="M3.25 12h17.5M12 3.25c2.3 2.4 3.5 5.3 3.5 8.75s-1.2 6.35-3.5 8.75c-2.3-2.4-3.5-5.3-3.5-8.75S9.7 5.65 12 3.25z"/>""",
        ["nouveau-client"] = $"""<circle cx="9.5" cy="8" r="3.5"/><path d="M3 19.5c.75-3.3 3.1-5.25 6.5-5.25 1.1 0 2.1.2 3 .6"/><circle {D}cx="17.5" cy="17" r="3.75"/><circle cx="17.5" cy="17" r="3.75"/><path d="M17.5 15.4v3.2M15.9 17h3.2"/>""",
        // Ouvrir un compte : carte bancaire, bande pleine.
        ["carte"] = $"""<path {D}d="M2.75 9h18.5v3H2.75z"/><rect x="2.75" y="5.25" width="18.5" height="13.5" rx="3"/><path d="M2.75 9.5h18.5M6.5 15h3.5"/>""",
        ["liste"] = $"""<path d="M9 6.5h11M9 12h11M9 17.5h11"/><rect {D}x="3.25" y="4.75" width="3.5" height="3.5" rx="1"/><rect x="3.25" y="4.75" width="3.5" height="3.5" rx="1"/><path {Point}d="M5 12h.01M5 17.5h.01"/>""",
        ["horloge"] = $"""<circle {D}cx="12" cy="12" r="8.75"/><circle cx="12" cy="12" r="8.75"/><path d="M12 7.5V12l3 2"/>""",
        ["balance"] = $"""<path d="M12 3.5v17M6 20.5h12M5 7h14"/><path {D}d="M2.5 14a2.75 2.75 0 0 0 5.5 0zM16 14a2.75 2.75 0 0 0 5.5 0z"/><path d="M5.25 7L2.5 14a2.75 2.75 0 0 0 5.5 0zM18.75 7L16 14a2.75 2.75 0 0 0 5.5 0z"/>""",
        ["telecharger"] = $"""<path {D}d="M4 15.5v2.75c0 .97.78 1.75 1.75 1.75h12.5c.97 0 1.75-.78 1.75-1.75V15.5z"/><path d="M4 15.5v2.75c0 .97.78 1.75 1.75 1.75h12.5c.97 0 1.75-.78 1.75-1.75V15.5M12 4v10.5M7.5 10l4.5 4.5 4.5-4.5"/>""",
        ["cadenas"] = $"""<rect {D}x="5" y="10.5" width="14" height="10" rx="2.5"/><rect x="5" y="10.5" width="14" height="10" rx="2.5"/><path d="M8.5 10.5V7.5a3.5 3.5 0 0 1 7 0v3M12 14.5v2"/>""",
        ["recherche"] = $"""<circle {D}cx="11" cy="11" r="6.75"/><circle cx="11" cy="11" r="6.75"/><path d="M20 20l-4.2-4.2"/>""",
        ["aide"] = $"""<circle {D}cx="12" cy="12" r="8.75"/><circle cx="12" cy="12" r="8.75"/><path d="M9.6 9.4a2.5 2.5 0 0 1 4.85.85c0 1.65-2.45 2.25-2.45 3.75"/><path {Point}d="M12 16.9h.01"/>""",
        ["cloche"] = $"""<path {D}d="M6.5 16.5V11a5.5 5.5 0 0 1 11 0v5.5L19 18H5z"/><path d="M6.5 16.5V11a5.5 5.5 0 0 1 11 0v5.5L19 18H5zM10.25 20.5a2 2 0 0 0 3.5 0"/>""",
        ["plus"] = """<path d="M12 5v14M5 12h14"/>""",
        ["fleche"] = """<path d="M7.5 16.5l9-9M9.5 7.5h7v7"/>""",
        ["retour"] = """<path d="M15 6l-6 6 6 6"/>""",
        ["suivant"] = """<path d="M9 6l6 6-6 6"/>""",
        ["actualiser"] = """<path d="M19.5 12a7.5 7.5 0 0 1-12.9 5.2M4.5 12a7.5 7.5 0 0 1 12.9-5.2M17.75 3.75v3.5h-3.5M6.25 20.25v-3.5h3.5"/>""",
        ["alerte"] = $"""<path {D}d="M10.3 4.3a2 2 0 0 1 3.4 0l7.6 13.2a2 2 0 0 1-1.7 3H4.4a2 2 0 0 1-1.7-3z"/><path d="M10.3 4.3a2 2 0 0 1 3.4 0l7.6 13.2a2 2 0 0 1-1.7 3H4.4a2 2 0 0 1-1.7-3zM12 9.5v4"/><path {Point}d="M12 16.9h.01"/>""",
        ["info"] = $"""<circle {D}cx="12" cy="12" r="8.75"/><circle cx="12" cy="12" r="8.75"/><path d="M12 11v5"/><path {Point}d="M12 7.6h.01"/>""",
        ["oeil"] = """<path d="M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7S2 12 2 12z"/><circle cx="12" cy="12" r="3"/>""",
        ["oeil-barre"] = """<path d="M10.7 5.1A10.4 10.4 0 0 1 12 5c6.4 0 10 7 10 7a13.2 13.2 0 0 1-1.7 2.7"/><path d="M6.6 6.6A13.5 13.5 0 0 0 2 12s3.6 7 10 7a9.7 9.7 0 0 0 5.4-1.6"/><path d="M9.9 9.9a3 3 0 1 0 4.2 4.2"/><path d="M2 2l20 20"/>""",
        ["coche"] = """<path d="M5 12.5l4.5 4.5L19 7.5"/>""",
        ["fermer"] = """<path d="M6 6l12 12M18 6L6 18"/>""",
        // Demandes d'accès en ligne.
        ["cle"] = $"""<circle {D}cx="8" cy="15.5" r="4.25"/><circle cx="8" cy="15.5" r="4.25"/><path d="M11 12.5l8.25-8.25M16.5 7l2.5 2.5M14 9.5l2 2"/>""",
        // Dépôt à confirmer : billet.
        ["especes"] = $"""<rect x="2.75" y="6" width="18.5" height="12" rx="2.5"/><circle {D}cx="12" cy="12" r="2.75"/><circle cx="12" cy="12" r="2.75"/><path {Point}d="M6.25 9.5h.01M17.75 14.5h.01"/>""",
        // Pièce d'identité expirée : document au coin plié.
        ["document"] = $"""<path {D}d="M14 3.5V8h4.5z"/><path d="M14 3.5H7.25c-.97 0-1.75.78-1.75 1.75v13.5c0 .97.78 1.75 1.75 1.75h9.5c.97 0 1.75-.78 1.75-1.75V8zM14 3.5V8h4.5M9 12.5h6M9 16h4"/>""",
        ["personne"] = $"""<circle {D}cx="12" cy="8" r="4"/><circle cx="12" cy="8" r="4"/><path d="M4.5 20.5c.9-3.6 3.8-5.75 7.5-5.75s6.6 2.15 7.5 5.75"/>""",
        // Rendez-vous.
        ["calendrier"] = $"""<path {D}d="M3.5 8a3 3 0 0 1 3-3h11a3 3 0 0 1 3 3v2h-17z"/><rect x="3.5" y="5" width="17" height="15.5" rx="3"/><path d="M3.5 10h17M8 3v4M16 3v4"/><path {Point}d="M8 14h.01M12 14h.01M16 14h.01M8 17.25h.01M12 17.25h.01"/>""",
        ["debit"] = """<path d="M12 19V5M5 12l7-7 7 7"/>""",
        ["credit"] = """<path d="M12 5v14M5 12l7 7 7-7"/>""",
        // Carte d'employé : photo, épaules, deux lignes d'informations (étape « Identifiants »).
        ["badge"] = """<rect x="2.5" y="5" width="19" height="14" rx="3"/><circle cx="8.5" cy="10.6" r="2.1"/><path d="M5.6 15.8c.6-1.5 1.7-2.3 2.9-2.3s2.3.8 2.9 2.3M14.5 10h4M14.5 13.5h2.6"/>""",
        // Code à usage unique : champ et trois points (étape « Code »).
        ["code-otp"] = """<rect x="2.5" y="6.5" width="19" height="11" rx="3"/><path d="M8 12h.01M12 12h.01M16 12h.01" stroke-width="2.8"/>""",
    };

    /// <summary>Étoile pleine du logo.</summary>
    public const string Etoile = """<svg width="28" height="28" viewBox="0 0 24 24" aria-hidden="true" class="sb-marque-etoile"><path d="M12 2l2.9 6.6 7.1.6-5.4 4.7 1.7 7-6.3-3.8-6.3 3.8 1.7-7L2 9.2l7.1-.6z" fill="currentColor"/></svg>""";

    /// <summary>Épaisseur de trait par défaut.</summary>
    public const double TraitParDefaut = 1.75;

    public static bool Existe(string nom) => Formes.ContainsKey(nom);

    public static string Svg(string nom, int taille = 20, double trait = TraitParDefaut)
    {
        if (!Formes.TryGetValue(nom, out var forme))
            throw new ArgumentException($"Icône inconnue : {nom}", nameof(nom));
        var t = trait.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"""<svg width="{taille}" height="{taille}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="{t}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">{forme}</svg>""";
    }
}
