using System.Globalization;
using System.Text;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Une valeur à dessiner, avec son libellé court (sous le titre de colonne) et complet (infobulle, lecteur d'écran).</summary>
public sealed record MesureHisto(string Libelle, string LibelleComplet, decimal Valeur);

/// <param name="Niveau">Hauteur de la barre, de 0 (bas de l'échelle) à 100 (haut).</param>
/// <param name="Evolution">Précision affichée sous la valeur : écart avec la colonne précédente (rien pour la première) ou part du total.</param>
public sealed record ColonneVue(string Libelle, string LibelleComplet, string Valeur, int Niveau, string? Evolution, bool Active);

/// <summary>
/// Graphique en colonnes (partiel <c>_Histogramme</c>), sans script. Deux dessins selon les données : des barres pour comparer des
/// quantités, hachurées et reliées par des pentes ; une courbe pour une grandeur suivie dans le temps. Les hauteurs sont des classes <c>.h-0…100</c> ; la courbe est
/// un SVG de 100 unités par colonne, étiré à la taille de la carte.
/// </summary>
/// <param name="Graduations">Du haut vers le bas, à intervalles égaux.</param>
/// <param name="Unite">Ajoutée à la valeur dans l'infobulle.</param>
/// <param name="Ligne">Tracé de la courbe, du centre de la première colonne à celui de la dernière ; nul pour des barres.</param>
/// <param name="Pentes">Pentes du haut d'une barre au haut de la suivante ; nul pour une courbe.</param>
public sealed record HistogrammeVue(string Titre, string Unite, IReadOnlyList<ColonneVue> Colonnes, IReadOnlyList<string> Graduations, string? Ligne, string? Pentes)
{
    private const int Intervalles = 4;
    /// <summary>Part de la colonne occupée par la barre ; la pente vers la suivante occupe le reste (même valeur que .hg--barres .hg-barre).</summary>
    private const int LargeurBarre = 88;

    public string Cadre => $"0 0 {Colonnes.Count * 100} 100";

    /// <summary>Surface sous la courbe.</summary>
    public string Aire => $"{Ligne}V100H50Z";

    /// <param name="plusPetitPas">Plus petit écart entre deux graduations (1 pour compter, 10 000 pour des francs).</param>
    /// <param name="depuisZero">Faux : l'échelle encadre la série au lieu de partir de zéro. La page doit alors le dire.</param>
    /// <param name="courbe">Vrai pour une grandeur suivie dans le temps : une courbe supporte une échelle qui ne part pas de zéro, pas une barre.</param>
    /// <param name="active">Colonne mise en avant quand aucune n'est visée ; la dernière par défaut.</param>
    public static HistogrammeVue? Depuis(string titre, string unite, IReadOnlyList<MesureHisto> serie, Func<decimal, string> valeur,
        Func<decimal, string> graduation, Func<MesureHisto, MesureHisto, string> evolution, decimal plusPetitPas = 1, bool depuisZero = true, int? active = null,
        string? premiere = null, bool courbe = false)
    {
        if (serie.Count == 0) return null;
        var (bas, pas) = Echelle(depuisZero ? 0 : serie.Min(m => m.Valeur), Math.Max(0, serie.Max(m => m.Valeur)), plusPetitPas);
        var enAvant = active ?? serie.Count - 1;
        var colonnes = serie.Select((m, i) => new ColonneVue(m.Libelle, m.LibelleComplet, valeur(m.Valeur),
            Math.Clamp((int)Math.Round((m.Valeur - bas) / (pas * Intervalles) * 100m, MidpointRounding.AwayFromZero), 0, 100),
            i == 0 ? premiere : evolution(serie[i - 1], m), i == enAvant)).ToList();

        return new HistogrammeVue(titre, unite, colonnes,
            Enumerable.Range(0, Intervalles + 1).Select(i => graduation(bas + pas * (Intervalles - i))).ToList(),
            courbe && colonnes.Count > 1 ? Tracer(colonnes) : null,
            courbe ? null : Relier(colonnes));
    }

    private static string Relier(IReadOnlyList<ColonneVue> colonnes) =>
        string.Concat(Enumerable.Range(0, colonnes.Count - 1).Select(i => string.Create(CultureInfo.InvariantCulture,
            $"M{i * 100 + LargeurBarre} {100 - colonnes[i].Niveau}L{(i + 1) * 100} {100 - colonnes[i + 1].Niveau}V100H{i * 100 + LargeurBarre}Z")));

    /// <summary>
    /// Courbe lissée qui passe par chaque valeur sans jamais la dépasser (interpolation cubique monotone) : entre deux points,
    /// elle n'invente ni creux ni bosse.
    /// </summary>
    private static string Tracer(IReadOnlyList<ColonneVue> colonnes)
    {
        var y = colonnes.Select(c => 100d - c.Niveau).ToArray();
        var pente = Enumerable.Range(0, y.Length - 1).Select(i => y[i + 1] - y[i]).ToArray();
        double Tangente(int i)
        {
            if (i == 0) return pente[0];
            if (i == y.Length - 1) return pente[^1];
            return pente[i - 1] * pente[i] <= 0 ? 0 : 2 * pente[i - 1] * pente[i] / (pente[i - 1] + pente[i]);
        }

        var trace = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"M50 {y[0]:0.##}"));
        for (var i = 0; i < pente.Length; i++)
            trace.Append(CultureInfo.InvariantCulture,
                $"C{i * 100 + 83.33:0.##} {y[i] + Tangente(i) / 3:0.##} {i * 100 + 116.67:0.##} {y[i + 1] - Tangente(i + 1) / 3:0.##} {i * 100 + 150} {y[i + 1]:0.##}");
        return trace.ToString();
    }

    /// <summary>Départ et pas de l'échelle : le plus petit pas de 1, 2, 2,5 ou 5 × 10ⁿ dont quatre intervalles contiennent la série.</summary>
    private static (decimal Bas, decimal Pas) Echelle(decimal min, decimal max, decimal plusPetitPas)
    {
        for (var puissance = plusPetitPas; ; puissance *= 10)
            foreach (var m in new[] { 1m, 2m, 2.5m, 5m })
            {
                var pas = m * puissance;
                if (pas % 1 != 0) continue;
                var bas = Math.Floor(min / pas) * pas;
                if (bas + pas * Intervalles >= max) return (bas, pas);
            }
    }
}
