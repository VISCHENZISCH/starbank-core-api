namespace StarBank.Application.Common;

/// <summary>Calculs communs aux listes paginées.</summary>
internal static class Pagination
{
    /// <summary>
    /// Lignes à sauter avant la page. Plafonné : une page démesurée (?page=2147483647) donne une page vide,
    /// au lieu d'un dépassement d'entier, donc d'un OFFSET négatif que PostgreSQL refuse (erreur 500).
    /// </summary>
    public static int Decalage(int page, int taille) => (int)Math.Min((page - 1L) * taille, int.MaxValue);

    /// <summary>Ramène la page à 1 au moins et la taille entre 1 et <paramref name="tailleMax"/>.</summary>
    public static (int Page, int Taille) Borner(int page, int taille, int tailleMax) =>
        (Math.Max(page, 1), Math.Clamp(taille, 1, tailleMax));
}
