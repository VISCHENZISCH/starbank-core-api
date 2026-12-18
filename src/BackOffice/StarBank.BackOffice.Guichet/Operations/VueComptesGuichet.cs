using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Guichet.ApiCore;

namespace StarBank.BackOffice.Guichet.Operations;

/// <summary>Recherche d'un compte au guichet, déjà mise en forme.</summary>
public sealed class VueComptesGuichet
{
    public const int LongueurMaxRecherche = 60;

    public string? Texte { get; init; }
    public IReadOnlyList<CompteChoixVue> Lignes { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public string TexteVide { get; init; } = string.Empty;
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;
    public string Url => LiensGuichet.RechercheComptes(Texte);

    /// <summary>Recherche nettoyée : espaces retirés, 60 caractères au plus, null si vide.</summary>
    public static string? NettoyerRecherche(string? q)
    {
        var t = q?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > LongueurMaxRecherche ? t[..LongueurMaxRecherche].TrimEnd() : t;
    }

    public static VueComptesGuichet Depuis(IReadOnlyList<CompteGuichet> comptes, string? texte) => new()
    {
        Texte = texte,
        Lignes = comptes.Select(VueOperation.Choix).ToList(),
        Decompte = comptes.Count switch
        {
            0 => "0 compte",
            1 => "1 compte" + (texte is null ? "" : " correspondant"),
            var n => $"{n} comptes" + (texte is null ? "" : " correspondants"),
        },
        TitreVide = texte is null ? "Aucun compte" : "Aucun compte ne correspond",
        TexteVide = texte is null
            ? "Les comptes de l'agence apparaîtront ici."
            : "Vérifiez le numéro (CPT-0091) ou l'orthographe du nom du titulaire.",
    };

    public static VueComptesGuichet Erreur(ApiCoreException e, string reference, string? texte) => new()
    {
        Texte = texte,
        MessageErreur = VueCaisse.MessageErreurApi(e),
        ReferenceIncident = reference,
    };
}
