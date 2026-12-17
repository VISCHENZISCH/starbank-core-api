namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Pagination côté serveur : 1 2 3 … 31 (Liste-clients.dc.html).</summary>
public sealed record Pagination(int Page, int Taille, int Total, Func<int, string> Url)
{
    public int NombrePages => Math.Max(1, (int)Math.Ceiling(Total / (double)Math.Max(1, Taille)));

    /// <summary>Numéros affichés ; null = points de suspension.</summary>
    public IReadOnlyList<int?> Numeros()
    {
        var n = NombrePages;
        if (n <= 5) return Enumerable.Range(1, n).Select(i => (int?)i).ToList();
        var autour = new SortedSet<int> { 1, n, Page };
        if (Page <= 3) { autour.UnionWith([1, 2, 3]); }
        else if (Page >= n - 2) { autour.UnionWith([n - 2, n - 1, n]); }
        else { autour.UnionWith([Page - 1, Page + 1]); }

        var resultat = new List<int?>();
        int? precedent = null;
        foreach (var i in autour.Where(i => i >= 1 && i <= n))
        {
            if (precedent is not null && i - precedent > 1) resultat.Add(null);
            resultat.Add(i);
            precedent = i;
        }
        return resultat;
    }
}

/// <summary>Indicateur d'étapes (Ouvrir-compte.dc.html) : étape courante en blanc, étapes faites en vert.</summary>
public sealed record Etapes(IReadOnlyList<string> Libelles, int Courante);
