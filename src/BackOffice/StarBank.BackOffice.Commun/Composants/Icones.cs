namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Icônes au trait des maquettes (DESIGN.md §8 : SVG uniquement, jamais d'emoji).
/// Le trait suit la couleur du texte (currentColor) : aucune couleur en dur dans les vues.
/// </summary>
public static class Icones
{
    private static readonly Dictionary<string, string> Formes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["accueil"] = """<path d="M4 11l8-7 8 7v9H4z"/><path d="M10 20v-6h4v6"/>""",
        ["clients"] = """<circle cx="9" cy="8" r="3.5"/><path d="M2.5 20c.8-3.6 3.4-5.5 6.5-5.5s5.7 1.9 6.5 5.5"/><path d="M16 4.5a3.5 3.5 0 010 7M18 14.5c2 .7 3.2 2.6 3.5 5.5"/>""",
        ["comptes"] = """<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 10h18M7 15h4"/>""",
        ["globe"] = """<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c2.5 2.8 3.8 5.8 3.8 9s-1.3 6.2-3.8 9c-2.5-2.8-3.8-5.8-3.8-9S9.5 5.8 12 3z"/>""",
        ["nouveau-client"] = """<circle cx="10" cy="8" r="3.5"/><path d="M3.5 20c.8-3.6 3.4-5.5 6.5-5.5 1.6 0 3 .5 4.2 1.4M18 14v6M15 17h6"/>""",
        ["carte"] = """<rect x="3" y="6" width="18" height="13" rx="2"/><path d="M16 12.5h2M3 9h15"/>""",
        ["liste"] = """<path d="M8 6h13M8 12h13M8 18h13M3 6h.5M3 12h.5M3 18h.5"/>""",
        ["horloge"] = """<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>""",
        ["balance"] = """<path d="M12 3v18M5 21h14M5 7h14M5 7l-3 7a3 3 0 006 0zM19 7l-3 7a3 3 0 006 0z"/>""",
        ["telecharger"] = """<path d="M12 4v11M7 10l5 5 5-5M4 20h16"/>""",
        ["cadenas"] = """<rect x="5" y="10" width="14" height="10" rx="2"/><path d="M8 10V7a4 4 0 018 0v3"/>""",
        ["recherche"] = """<circle cx="11" cy="11" r="7"/><path d="M20 20l-4-4"/>""",
        ["aide"] = """<circle cx="12" cy="12" r="9"/><path d="M9.5 9.5a2.5 2.5 0 114 2c-.9.6-1.5 1.1-1.5 2.2M12 17v.5"/>""",
        ["cloche"] = """<path d="M6 16V11a6 6 0 0112 0v5l2 2H4z"/><path d="M10 21h4"/>""",
        ["plus"] = """<path d="M12 5v14M5 12h14"/>""",
        ["fleche"] = """<path d="M7 17L17 7M9 7h8v8"/>""",
        ["retour"] = """<path d="M15 6l-6 6 6 6"/>""",
        ["actualiser"] = """<path d="M20 11a8 8 0 10-2.3 5.7"/><path d="M20 5v6h-6"/>""",
        ["alerte"] = """<path d="M12 3l10 18H2z"/><path d="M12 10v5M12 18v.5"/>""",
        ["info"] = """<circle cx="12" cy="12" r="9"/><path d="M12 8v5M12 16.5v.5"/>""",
        ["oeil"] = """<path d="M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7S2 12 2 12z"/><circle cx="12" cy="12" r="3"/>""",
        ["oeil-barre"] = """<path d="M10.7 5.1A10.4 10.4 0 0 1 12 5c6.4 0 10 7 10 7a13.2 13.2 0 0 1-1.7 2.7"/><path d="M6.6 6.6A13.5 13.5 0 0 0 2 12s3.6 7 10 7a9.7 9.7 0 0 0 5.4-1.6"/><path d="M9.9 9.9a3 3 0 1 0 4.2 4.2"/><path d="M2 2l20 20"/>""",
        ["coche"] = """<path d="M5 12.5l4.5 4.5L19 7.5"/>""",
        ["fermer"] = """<path d="M6 6l12 12M18 6L6 18"/>""",
        ["cle"] = """<path d="M11 12l9-9M16 7l3 3M8 11a4 4 0 100 8 4 4 0 000-8z"/>""",
        ["especes"] = """<path d="M3 6h18v12H3zM12 9.5a2.5 2.5 0 100 5 2.5 2.5 0 000-5z"/>""",
        ["document"] = """<path d="M6 3h9l4 4v14H6zM14 3v5h5M9 13h7M9 17h5"/>""",
        ["personne"] = """<path d="M12 12a4 4 0 100-8 4 4 0 000 8zM4 21c1-4 4-6 8-6s7 2 8 6"/>""",
        ["debit"] = """<path d="M12 19V5M5 12l7-7 7 7"/>""",
        ["credit"] = """<path d="M12 5v14M5 12l7 7 7-7"/>""",
        ["qr"] = """<rect x="4" y="4" width="6" height="6" rx="1"/><rect x="14" y="4" width="6" height="6" rx="1"/><rect x="4" y="14" width="6" height="6" rx="1"/><path d="M14 14h2v2h-2zM18 18h2v2h-2zM18 14h2M14 20h2"/>""",
        ["connexion"] = """<path d="M10 17l5-5-5-5M15 12H3"/><path d="M14 4h4a2 2 0 012 2v12a2 2 0 01-2 2h-4"/>""",
        ["bouclier"] = """<path d="M12 3l8 3v6c0 4.5-3.4 8.2-8 9-4.6-.8-8-4.5-8-9V6z"/><path d="M9 12l2 2 4-4"/>""",
        ["echange"] = """<path d="M4 8h14M14 4l4 4-4 4M20 16H6M10 12l-4 4 4 4"/>""",
        ["barres"] = """<path d="M5 20v-6M10 20V9M15 20v-9M20 20V5"/>""",
    };

    /// <summary>Étoile pleine du logo.</summary>
    public const string Etoile = """<svg width="28" height="28" viewBox="0 0 24 24" aria-hidden="true" class="sb-marque-etoile"><path d="M12 2l2.9 6.6 7.1.6-5.4 4.7 1.7 7-6.3-3.8-6.3 3.8 1.7-7L2 9.2l7.1-.6z" fill="currentColor"/></svg>""";

    public static bool Existe(string nom) => Formes.ContainsKey(nom);

    public static string Svg(string nom, int taille = 20, double trait = 2)
    {
        if (!Formes.TryGetValue(nom, out var forme))
            throw new ArgumentException($"Icône inconnue : {nom}", nameof(nom));
        var t = trait.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"""<svg width="{taille}" height="{taille}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="{t}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">{forme}</svg>""";
    }
}
