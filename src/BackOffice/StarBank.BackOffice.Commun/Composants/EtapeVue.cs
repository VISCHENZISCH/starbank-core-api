namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Une étape d'un parcours en plusieurs écrans, affichée par <c>_Etapes</c>.</summary>
public sealed record EtapeVue(int Numero, string Libelle, bool Faite, bool Courante)
{
    /// <summary>Les étapes d'un parcours, numérotées à partir de 1.</summary>
    public static IReadOnlyList<EtapeVue> Lister(int courante, params string[] libelles) =>
        libelles.Select((l, i) => new EtapeVue(i + 1, l, i + 1 < courante, i + 1 == courante)).ToList();
}
