using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>Bande de chiffres clés (DESIGN.md §7) : une seule carte, cellules séparées par un trait.</summary>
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
/// Avec <c>chargement</c>, affiche le squelette de la maquette à la place de la valeur.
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

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "sb-kpi");

        var html = $"<p class=\"sb-caption\">{Html.E(Libelle)}</p>";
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
            html += $"<p class=\"{classeSous}\">{Html.E(Sous ?? "")}</p>";
        }
        output.Content.SetHtmlContent(html);
    }
}
