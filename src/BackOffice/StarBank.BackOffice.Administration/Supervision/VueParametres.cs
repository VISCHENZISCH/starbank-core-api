using System.Globalization;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.Supervision;

/// <param name="Valeur">Déjà mise en forme (« 1 000 000 F », « Oui »).</param>
/// <param name="Avertissement">Renseigné quand le back-office applique, pour la même règle, une valeur différente de celle de l'API Core.</param>
public sealed record LigneParametre(string Categorie, string Cle, string Libelle, string Valeur, OrigineParametre Origine, string Description, string? Avertissement, SourceParametre Source);

public sealed record GroupeParametres(string Categorie, IReadOnlyList<LigneParametre> Lignes);

/// <summary>
/// Page « Paramètres » : fusionne les réglages que l'API Core applique (GET /api/admin/parametres) et ceux que seul le
/// back-office applique. Une règle « Manquant » que l'API fournit désormais disparaît ; un réglage du back-office qui double
/// celui de l'API (même clé) n'est montré, avec un avertissement, que si les valeurs diffèrent.
/// </summary>
public static class VueParametres
{
    /// <summary>
    /// Règles du back-office : celles que les autres modules déclarent (<see cref="ReglageBackOffice"/>, par exemple le seuil
    /// de validation du guichet, lu dans ses propres règles et non recopié ici), puis celles de l'Administration.
    /// </summary>
    public static IReadOnlyList<ParametreBanque> DuBackOffice(ConfigurationPostes postes, IEnumerable<ReglageBackOffice>? declares = null) =>
    [
        .. (declares ?? []).Select(r => new ParametreBanque(r.Categorie, r.Cle, r.Libelle, r.Valeur, OrigineParametre.BackOffice, r.Description, r.Source)),
        new("Comptes", "Code:Comptes:DepotInitialMinimum", "Dépôt initial minimum", "10000", OrigineParametre.Manquant, "À l'ouverture d'un compte par le conseiller.", SourceParametre.Code),
        new("Comptes", "Code:Comptes:DepotInitialMaximum", "Dépôt initial maximum", "100000000", OrigineParametre.Manquant, "Au-delà, l'ouverture passe par la direction d'agence.", SourceParametre.Code),
        new("Décisions", "BackOffice:MotifMinimum", "Motif d'une décision", "20", OrigineParametre.BackOffice,
            "Nombre minimal de caractères du motif, vérifié par le back-office ; l'API Core limite le motif à 500 caractères.", SourceParametre.Code),
        new("Journal", "BackOffice:VerificationExportMaxMo", "Taille d'un export à vérifier (Mo)", (IAdministrationApi.TailleMaxVerification / (1024 * 1024)).ToString(CultureInfo.InvariantCulture),
            OrigineParametre.BackOffice, "Taille maximale du fichier téléversé dans « Vérifier un export ».", SourceParametre.Code),
        new("Postes", "BackOffice:Postes:ExigerReseauInterne", "Réseau interne exigé à la connexion", postes.ExigerReseauInterne ? "true" : "false",
            OrigineParametre.BackOffice, "Le back-office refuse la connexion d'un poste hors des réseaux internes (voir « Postes autorisés »).", SourceParametre.Configuration),
    ];

    public static IReadOnlyList<GroupeParametres> Fusionner(IReadOnlyList<ParametreBanque> api, IReadOnlyList<ParametreBanque> backOffice)
    {
        var parCle = api.ToDictionary(p => p.Cle, StringComparer.OrdinalIgnoreCase);
        var lignes = api.Select(p => Ligne(p, null)).ToList();
        foreach (var p in backOffice)
        {
            if (!parCle.TryGetValue(p.Cle, out var doublon)) { lignes.Add(Ligne(p, null)); continue; }
            if (p.Origine == OrigineParametre.Manquant) continue; // l'API Core la fournit désormais
            if (Egales(p.Valeur, doublon.Valeur)) continue; // même règle, même valeur : celle de l'API suffit
            lignes.Add(Ligne(p, $"L'API Core applique {MiseEnForme(doublon).ToLowerInvariant()} : les deux valeurs doivent être alignées."));
        }
        return lignes.GroupBy(l => l.Categorie).Select(g => new GroupeParametres(g.Key, g.ToList())).ToList();
    }

    private static LigneParametre Ligne(ParametreBanque p, string? avertissement) =>
        new(p.Categorie, p.Cle, p.Libelle, MiseEnForme(p), p.Origine, p.Description, avertissement, p.Source);

    private static bool Egales(string a, string b) =>
        decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out var x)
        && decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out var y)
            ? x == y
            : string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static readonly string[] MotsMontant = ["Seuil", "Montant", "Fonds", "Depot"];

    /// <summary>Valeur invariante de l'API → texte français : montants en francs, booléens en Oui / Non, entiers groupés.</summary>
    public static string MiseEnForme(ParametreBanque p)
    {
        var v = p.Valeur.Trim();
        if (bool.TryParse(v, out var b)) return b ? "Oui" : "Non";
        if (!decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n)) return v;
        if (MotsMontant.Any(m => p.Cle.Contains(m, StringComparison.OrdinalIgnoreCase))) return Format.Francs(n);
        return n == decimal.Truncate(n) && Math.Abs(n) < 1_000_000_000m ? Format.Entier((int)n) : n.ToString("#,0.##", Format.Nombres);
    }
}
