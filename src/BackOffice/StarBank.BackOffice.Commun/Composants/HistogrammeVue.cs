using System.Globalization;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Une valeur à dessiner, avec son libellé court (sous le titre de colonne) et complet (infobulle, lecteur d'écran).</summary>
public sealed record MesureHisto(string Libelle, string LibelleComplet, decimal Valeur);

/// <param name="Niveau">Hauteur de la barre, de 0 (bas de l'échelle) à 100 (haut).</param>
/// <param name="Evolution">Précision affichée sous la valeur : écart avec la colonne précédente (rien pour la première) ou part du total.</param>
public sealed record ColonneVue(string Libelle, string LibelleComplet, string Valeur, int Niveau, string? Evolution, bool Active);

/// <summary>
/// Histogramme à barres hachurées reliées par des pentes (partiel <c>_Histogramme</c>), sans script : les hauteurs sont des
/// classes <c>.h-0…100</c>, les pentes un SVG de 100 unités par colonne, étiré à la taille de la carte.
/// </summary>
/// <param name="Graduations">Du haut vers le bas, à intervalles égaux.</param>
/// <param name="Unite">Ajoutée à la valeur dans l'infobulle.</param>
public sealed record HistogrammeVue(string Titre, string Unite, IReadOnlyList<ColonneVue> Colonnes, IReadOnlyList<string> Graduations, string Pentes)
{
    private const int Intervalles = 4;
    /// <summary>Part de la colonne occupée par la barre ; la pente vers la suivante occupe le reste (même valeur que .hg-barre).</summary>
    private const int LargeurBarre = 88;

    public string Cadre => $"0 0 {Colonnes.Count * 100} 100";

    /// <param name="plusPetitPas">Plus petit écart entre deux graduations (1 pour compter, 10 000 pour des francs).</param>
    /// <param name="depuisZero">Faux : l'échelle encadre la série au lieu de partir de zéro. La page doit alors le dire.</param>
    /// <param name="active">Colonne mise en avant quand aucune n'est visée ; la dernière par défaut.</param>
    public static HistogrammeVue? Depuis(string titre, string unite, IReadOnlyList<MesureHisto> serie, Func<decimal, string> valeur,
        Func<decimal, string> graduation, Func<MesureHisto, MesureHisto, string> evolution, decimal plusPetitPas = 1, bool depuisZero = true, int? active = null,
        string? premiere = null)
    {
        if (serie.Count == 0) return null;
        var (bas, pas) = Echelle(depuisZero ? 0 : serie.Min(m => m.Valeur), Math.Max(0, serie.Max(m => m.Valeur)), plusPetitPas);
        var enAvant = active ?? serie.Count - 1;
        var colonnes = serie.Select((m, i) => new ColonneVue(m.Libelle, m.LibelleComplet, valeur(m.Valeur),
            Math.Clamp((int)Math.Round((m.Valeur - bas) / (pas * Intervalles) * 100m, MidpointRounding.AwayFromZero), 0, 100),
            i == 0 ? premiere : evolution(serie[i - 1], m), i == enAvant)).ToList();

        var pentes = string.Concat(Enumerable.Range(0, colonnes.Count - 1).Select(i =>
            string.Create(CultureInfo.InvariantCulture, $"M{i * 100 + LargeurBarre} {100 - colonnes[i].Niveau}L{(i + 1) * 100} {100 - colonnes[i + 1].Niveau}V100H{i * 100 + LargeurBarre}Z")));
        return new HistogrammeVue(titre, unite, colonnes,
            Enumerable.Range(0, Intervalles + 1).Select(i => graduation(bas + pas * (Intervalles - i))).ToList(), pentes);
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
