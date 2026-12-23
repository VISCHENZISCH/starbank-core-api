using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Bandeau d'erreur (DESIGN.md §7) : titre, explication, référence d'incident et bouton Réessayer.
/// <c>&lt;sb-bandeau-erreur titre="…" reference="INC-7F3A-21" reessayer-href="/"&gt;texte&lt;/sb-bandeau-erreur&gt;</c>
/// </summary>
[HtmlTargetElement("sb-bandeau-erreur")]
public sealed class BandeauErreurTagHelper : TagHelper
{
    public string Titre { get; set; } = string.Empty;
    public string? Reference { get; set; }
    public string? ReessayerHref { get; set; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var texte = (await output.GetChildContentAsync()).GetContent();
        if (Reference is not null)
            texte += $" Référence d'incident : <span class=\"bandeau-err-ref\">{Html.E(Reference)}</span>";

        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("role", "alert");
        output.Attributes.SetAttribute("class", "bandeau-err");
        var bouton = ReessayerHref is null ? "" :
            $"<a href=\"{Html.E(ReessayerHref)}\" class=\"bp tr\">Réessayer</a>";
        output.Content.SetHtmlContent(
            $"<span class=\"bandeau-err-icone\">{Icones.Svg("alerte", 20)}</span>" +
            $"<div class=\"bandeau-err-corps\"><p class=\"bandeau-err-titre\">{Html.E(Titre)}</p><p class=\"bandeau-err-texte\">{texte}</p></div>" +
            bouton);
    }
}
