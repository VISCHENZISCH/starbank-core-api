using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Administration.Supervision;

/// <summary>Résultat de la vérification d'un export du journal, déjà mis en forme.</summary>
public sealed record VueVerificationExport(
    IssueVerificationExport Issue, string Titre, StatutPastille Pastille, string Explication, string Verdict,
    string Entrees, string Date, string Auteur, string EmpreinteFichier, string EmpreinteRecalculee, string Contenu)
{
    public const string MessageFichierVide = "Choisissez le fichier d'export à vérifier.";
    public static string MessageFichierTropGros => $"Ce fichier est trop volumineux pour être vérifié ({IAdministrationApi.TailleMaxVerificationTexte} au plus).";

    /// <summary>« Export complet de la période » ou « Export filtré : … » (filtres déclarés par le fichier et comptés dans l'empreinte).</summary>
    public static string DecrireContenu(string? filtres) =>
        string.IsNullOrWhiteSpace(filtres) ? "Export complet de la période" : $"Export filtré : {filtres}";
    public const string MessageNonXml = "Ce fichier n'est pas un export XML du journal d'audit.";

    public static VueVerificationExport Depuis(VerificationExport v)
    {
        var (titre, pastille, explication) = v.Issue switch
        {
            IssueVerificationExport.Integre => ("Export intègre", StatutPastille.Ok,
                "Le contenu n'a pas été modifié depuis l'export, et cet export figure au journal d'audit."),
            IssueVerificationExport.Inconnu => ("Export inconnu", StatutPastille.Attente,
                "Le fichier est cohérent avec sa propre empreinte, mais aucun export de StarBank ne la porte : il a pu être fabriqué, ou modifié puis ré-empreinté."),
            _ => ("Export modifié", StatutPastille.Erreur,
                "Le contenu du fichier ne correspond plus à son empreinte : il a été modifié depuis l'export."),
        };
        return new VueVerificationExport(
            v.Issue, titre, pastille, explication, v.Verdict, Format.Entier(v.NombreEntrees),
            v.ExporteLe is { } le ? Format.DateHeure(le) : "Aucun export enregistré",
            v.ExportePar ?? "—",
            string.IsNullOrWhiteSpace(v.EmpreinteFichier) ? "absente du fichier" : v.EmpreinteFichier,
            v.EmpreinteRecalculee,
            DecrireContenu(v.Filtres));
    }
}
