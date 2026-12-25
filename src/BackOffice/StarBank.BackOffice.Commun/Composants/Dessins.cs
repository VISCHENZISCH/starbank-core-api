using System.Globalization;
using System.Text;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Un dessin du catalogue : wwwroot/img/avatars/{Nom}.svg.</summary>
public sealed record Dessin(string Nom, string Libelle)
{
    public string Url => $"/img/avatars/{Nom}.svg";
}

/// <summary>
/// Dessins affichés à la place des initiales. Client : un dessin de nature tiré de son nom ; il garde toujours le même, sur tous les
/// écrans, sans rien enregistrer. Employé : l'image de son statut, tant qu'il n'a pas choisi un dessin de nature ou envoyé sa photo.
/// </summary>
public static class Dessins
{
    /// <summary>Une personne devant son poste.</summary>
    public static readonly Dessin Employe = new("employe", "Employé");

    /// <summary>Une personne en costume.</summary>
    public static readonly Dessin Administrateur = new("administrateur", "Administrateur");

    public static Dessin ParDefaut(bool administrateur) => administrateur ? Administrateur : Employe;

    /// <summary>Dessins de nature. L'ordre compte : le changer, ou en ajouter un, change ceux des clients.</summary>
    public static readonly IReadOnlyList<Dessin> Tous =
    [
        new("pigeon-gris", "Pigeon gris"),
        new("pigeon-blanc", "Pigeon blanc"),
        new("pigeon-brun", "Pigeon brun"),
        new("pigeon-noir", "Pigeon noir"),
        new("pigeon-tachete", "Pigeon tacheté"),
        new("pigeon-huppe", "Pigeon huppé"),
        new("pigeon-dormeur", "Pigeon dormeur"),
        new("pigeon-face", "Pigeon de face"),
        new("chouette", "Chouette"),
        new("calao", "Calao"),
        new("perroquet", "Perroquet gris"),
        new("coq", "Coq"),
        new("rouge-gorge", "Rouge-gorge"),
        new("flamant", "Flamant rose"),
        new("renard", "Renard"),
        new("tortue", "Tortue"),
        new("lion", "Lion"),
        new("elephant", "Éléphant"),
        new("baobab", "Baobab"),
        new("tournesol", "Tournesol"),
    ];

    /// <summary>Parmi les dessins de nature : les images de statut ne se choisissent pas, elles suivent le métier de l'employé.</summary>
    public static Dessin? Trouver(string? nom) => Tous.FirstOrDefault(d => d.Nom == nom);

    /// <summary>« Awa DOSSOU » et « Dossou Awa » donnent le même dessin : les écrans n'écrivent pas tous le nom dans le même ordre.</summary>
    public static Dessin PourNom(string nom)
    {
        var lettres = new StringBuilder();
        foreach (var c in nom.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                lettres.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return Tirer(string.Join(' ', lettres.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)));
    }

    /// <summary>FNV-1a, puis le mélange final de MurmurHash3 : string.GetHashCode change à chaque démarrage, le dessin changerait avec lui.</summary>
    private static Dessin Tirer(string cle)
    {
        var h = 2166136261u;
        foreach (var o in Encoding.UTF8.GetBytes(cle)) h = unchecked((h ^ o) * 16777619u);
        h = unchecked((h ^ (h >> 16)) * 0x85EBCA6Bu);
        h = unchecked((h ^ (h >> 13)) * 0xC2B2AE35u);
        h ^= h >> 16;
        return Tous[(int)(h % (uint)Tous.Count)];
    }
}
