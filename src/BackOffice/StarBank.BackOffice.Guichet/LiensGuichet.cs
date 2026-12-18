using StarBank.BackOffice.Guichet.ApiCore;

namespace StarBank.BackOffice.Guichet;

/// <summary>Adresses des pages du module, pour ne les écrire qu'à un seul endroit.</summary>
public static class LiensGuichet
{
    public const string Caisse = "/Guichet/Caisse";
    public const string Comptes = "/Guichet/Comptes";
    public const string Journal = "/Guichet/Journal";
    public const string Operation = "/Guichet/Operation";

    public static string CodeSens(SensGuichet s) => s == SensGuichet.Retrait ? "retrait" : "depot";

    /// <summary>« depot » (ou rien) → dépôt, « retrait » → retrait ; toute autre valeur : aucune.</summary>
    public static SensGuichet? LireSens(string? code) => code switch
    {
        null or "" or "depot" => SensGuichet.Depot,
        "retrait" => SensGuichet.Retrait,
        _ => null
    };

    /// <summary>« /Guichet/Operation?sens=retrait&amp;compte=CPT-0091 ».</summary>
    public static string NouvelleOperation(SensGuichet sens, string? compte = null) =>
        $"{Operation}?sens={CodeSens(sens)}" + (string.IsNullOrEmpty(compte) ? "" : "&compte=" + Uri.EscapeDataString(compte));

    public static string RechercheComptes(string? q) =>
        string.IsNullOrEmpty(q) ? Comptes : $"{Comptes}?q={Uri.EscapeDataString(q)}";
}
