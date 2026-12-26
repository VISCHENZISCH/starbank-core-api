using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Chiffres clés (DESIGN.md §7) : une seule bande, un chiffre par cellule, séparées par un filet vertical de 1 px.</summary>
[HtmlTargetElement("sb-kpis")]
public sealed class KpisTagHelper : TagHelper
{
    public string LibelleAria { get; set; } = "Indicateurs";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "section";
        output.Attributes.SetAttribute("aria-label", LibelleAria);
        output.Attributes.SetAttribute("class", "sb-kpis");
    }
}

public enum TendanceKpi { Neutre, Hausse, Alerte, Vide }

/// <summary>
/// <c>&lt;sb-kpi libelle="ENCOURS" valeur="412,8" unite=" M FCFA" sous="+4,2 % ce mois" tendance="Hausse" /&gt;</c>.
/// Avec <c>chargement</c>, affiche un squelette à la place de la valeur.
/// </summary>
[HtmlTargetElement("sb-kpi", ParentTag = "sb-kpis", TagStructure = TagStructure.WithoutEndTag)]
public sealed class KpiTagHelper : TagHelper
{
    public string Libelle { get; set; } = string.Empty;
    public string? Valeur { get; set; }
    public string? Unite { get; set; }
    public string? Sous { get; set; }
    public TendanceKpi Tendance { get; set; } = TendanceKpi.Neutre;
    public bool Chargement { get; set; }
    /// <summary>Part de 0 à 100, dessinée en jauge segmentée sous le chiffre ; nulle : pas de jauge.</summary>
    public int? Jauge { get; set; }
    /// <summary>Icône de la carte ; par défaut, celle associée au libellé.</summary>
    public string? Icone { get; set; }

    /// <summary>Icône de chaque chiffre clé connu : le même chiffre garde la même icône d'un écran à l'autre.</summary>
    private static readonly Dictionary<string, string> IconesParLibelle = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ENCOURS"] = "graphique", ["CLIENTS"] = "clients", ["NOUVEAUX CLIENTS"] = "nouveau-client",
        ["COMPTES"] = "comptes", ["COMPTES OUVERTS"] = "comptes", ["COMPTES OUVERTS CE MOIS"] = "comptes",
        ["ÉPARGNE"] = "epargne", ["BLOQUÉS"] = "cadenas",
        ["ACCÈS EN LIGNE ACTIFS"] = "globe", ["ACCÈS ACTIFS"] = "globe", ["ACCÈS GELÉS"] = "cadenas", ["DEMANDES EN ATTENTE"] = "horloge",
        ["OPÉRATIONS"] = "especes", ["ENTRÉES"] = "credit", ["SORTIES"] = "debit", ["EN ATTENTE"] = "horloge",
        ["DÉCISIONS"] = "balance", ["VALIDÉES"] = "valide", ["REJETÉES"] = "rejete", ["MONTANT VALIDÉ"] = "valide", ["MONTANT REJETÉ"] = "rejete",
        ["LIGNES DU RELEVÉ"] = "liste", ["RAPPROCHÉES"] = "balance", ["À EXPLIQUER"] = "alerte", ["JUSTIFIÉES"] = "document",
        ["COMPTES VÉRIFIÉS"] = "comptes", ["SOLDES FAUX"] = "alerte", ["ÉCARTS DE CAISSE"] = "especes", ["CAISSES NON CLÔTURÉES"] = "horloge",
        ["CONSEILLERS ACTIFS"] = "employe", ["CLIENTS SUIVIS"] = "clients", ["CLIENTS À REPRENDRE"] = "compte-coupe", ["SANS CONSEILLER"] = "alerte",
        ["ÉVÉNEMENTS"] = "liste", ["ACTIONS SENSIBLES"] = "bouclier", ["REFUS ET ERREURS"] = "alerte",
        ["EMPLOYÉS"] = "employe", ["EMPLOYÉS ACTIFS"] = "employe", ["DÉSACTIVÉS"] = "compte-coupe", ["MOTS DE PASSE PROVISOIRES"] = "mdp-provisoire",
        ["CONNECTÉS AUJOURD'HUI"] = "employe", ["SESSIONS OUVERTES"] = "ecran", ["CONNEXIONS 24 H"] = "cle", ["INCIDENTS 24 H"] = "alerte",
        ["CONNEXIONS RÉUSSIES"] = "valide", ["CONNEXIONS REFUSÉES"] = "rejete", ["REFUS AUJOURD'HUI"] = "alerte", ["ESSAIS BLOQUÉS"] = "verrouiller",
    };

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "sb-kpi");

        var icone = Icone ?? IconesParLibelle.GetValueOrDefault(Libelle);
        var pictogramme = icone is null ? "" : $"<span class=\"sb-kpi-icone\">{Icones.Svg(icone, 24)}</span>";
        var html = $"<div class=\"sb-kpi-tete\">{pictogramme}<p class=\"sb-caption\">{Html.E(Libelle)}</p></div>";
        if (Chargement)
        {
            html += "<div class=\"sk sk-kpi-val\"></div><div class=\"sk sk-kpi-sous\"></div>";
        }
        else
        {
            var vide = Tendance == TendanceKpi.Vide;
            var classeSous = Tendance switch
            {
                TendanceKpi.Hausse => "sb-kpi-sous sb-kpi-sous--hausse",
                TendanceKpi.Alerte => "sb-kpi-sous sb-kpi-sous--alerte",
                TendanceKpi.Vide => "sb-kpi-sous sb-kpi-sous--vide",
                _ => "sb-kpi-sous"
            };
            html += $"<p class=\"sb-kpi-valeur{(vide ? " sb-kpi-valeur--vide" : "")}\">{Html.E(Valeur ?? "—")}<span class=\"sb-unite\">{Html.E(Unite ?? "")}</span></p>";
            if (Jauge is { } part)
                html += $"<div class=\"jauge\" aria-hidden=\"true\"><span class=\"l-{Math.Clamp(part, 0, 100)}\"></span></div>";
            var fleche = Tendance == TendanceKpi.Hausse ? Icones.Svg("fleche", 16) : "";
            html += $"<p class=\"{classeSous}\">{fleche}{Html.E(Sous ?? "")}</p>";
        }
        output.Content.SetHtmlContent(html);
    }
}
