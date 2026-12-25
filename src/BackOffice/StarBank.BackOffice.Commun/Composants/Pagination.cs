namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Pagination côté serveur : 1 2 3 4 5 … 31.</summary>
public sealed record Pagination(int Page, int Taille, int Total, Func<int, string> Url)
{
    public int NombrePages => Math.Max(1, (int)Math.Ceiling(Total / (double)Math.Max(1, Taille)));

    /// <summary>Numéros affichés ; null = points de suspension. La page d'avant et celle d'après sont toujours visibles, et la barre
    /// garde sept cases dès qu'il y a plus de sept pages : les boutons ne se déplacent pas quand on avance.</summary>
    public IReadOnlyList<int?> Numeros()
    {
        var n = NombrePages;
        if (n <= 7) return Enumerable.Range(1, n).Select(i => (int?)i).ToList();
        var autour = new SortedSet<int> { 1, n };
        if (Page <= 4) { autour.UnionWith([2, 3, 4, 5]); }
        else if (Page >= n - 3) { autour.UnionWith([n - 4, n - 3, n - 2, n - 1]); }
        else { autour.UnionWith([Page - 1, Page, Page + 1]); }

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
