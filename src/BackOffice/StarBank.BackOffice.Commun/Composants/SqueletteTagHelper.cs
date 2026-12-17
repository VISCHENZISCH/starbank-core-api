using System.Text;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

public enum FormeSquelette { Taches, Lignes, Barres }

/// <summary>
/// Squelette de chargement (DESIGN.md §7, classe .sk), reprenant les motifs du tableau de bord :
/// liste de tâches (rond + deux lignes), lignes de tableau de 40 px, barres d'histogramme.
/// Pour une cellule de KPI, utiliser <c>&lt;sb-kpi chargement /&gt;</c>.
/// </summary>
[HtmlTargetElement("sb-squelette", TagStructure = TagStructure.WithoutEndTag)]
public sealed class SqueletteTagHelper : TagHelper
{
    private static readonly (string, string)[] LargeursTaches = [("w-80", "w-50"), ("w-70", "w-40"), ("w-85", "w-55"), ("w-60", "w-35")];
    private static readonly string[] HauteursBarres = ["h-45", "h-60", "h-52", "h-70", "h-64", "h-82", "h-92"];

    public FormeSquelette Forme { get; set; } = FormeSquelette.Lignes;
    public int Nombre { get; set; } = 5;
    public string? LibelleAria { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        if (LibelleAria is not null) output.Attributes.SetAttribute("aria-label", LibelleAria);
        output.Attributes.SetAttribute("aria-busy", "true");

        var html = new StringBuilder();
        switch (Forme)
        {
            case FormeSquelette.Taches:
                output.Attributes.SetAttribute("class", "sk-pile");
                for (var i = 0; i < Nombre; i++)
                {
                    var (l1, l2) = LargeursTaches[i % LargeursTaches.Length];
                    html.Append($"<div class=\"sk-tache\"><div class=\"sk sk-rond\"></div><div><div class=\"sk sk-l16 {l1}\"></div><div class=\"sk sk-l12 {l2}\"></div></div></div>");
                }
                break;
            case FormeSquelette.Barres:
                output.Attributes.SetAttribute("class", "histo histo--squelette");
                for (var i = 0; i < Nombre; i++)
                    html.Append($"<div class=\"sk {HauteursBarres[i % HauteursBarres.Length]}\"></div>");
                break;
            default:
                output.Attributes.SetAttribute("class", "sk-pile sk-pile--haut");
                for (var i = 0; i < Nombre; i++) html.Append("<div class=\"sk sk-l40\"></div>");
                break;
        }
        output.Content.SetHtmlContent(html.ToString());
    }
}
