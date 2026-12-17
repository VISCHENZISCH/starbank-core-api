using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Tableau de données .t (DESIGN.md §6) : lignes de 56 px, séparateurs 1 px, survol de ligne,
/// enveloppé dans un conteneur à défilement horizontal. <c>&lt;table sb-tableau&gt;…&lt;/table&gt;</c>
/// </summary>
[HtmlTargetElement("table", Attributes = "sb-tableau")]
public sealed class TableauTagHelper : TagHelper
{
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.Attributes.RemoveAll("sb-tableau");
        var autres = output.Attributes.TryGetAttribute("class", out var a) ? " " + a.Value : "";
        output.Attributes.SetAttribute("class", "t" + autres);
        output.PreElement.SetHtmlContent("<div class=\"t-defil\">");
        output.PostElement.SetHtmlContent("</div>");
    }
}
