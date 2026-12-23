using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Notification flottante (DESIGN.md §7) : confirmation d'une action sensible.
/// Le message vient de TempData (voir <see cref="Toast"/>) après une redirection.
/// </summary>
[HtmlTargetElement("sb-toast", TagStructure = TagStructure.WithoutEndTag)]
public sealed class ToastTagHelper : TagHelper
{
    public string? Message { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (string.IsNullOrWhiteSpace(Message)) { output.SuppressOutput(); return; }
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "toast");
        output.Attributes.SetAttribute("role", "status");
        output.Attributes.SetAttribute("data-sb-toast", "");
        output.Content.SetHtmlContent(
            $"<span class=\"toast-icone\">{Icones.Svg("coche", 20, 2.6)}</span>" +
            $"<p class=\"toast-texte\">{Html.E(Message)}</p>" +
            $"<button type=\"button\" class=\"toast-fermer\" aria-label=\"Fermer la notification\" data-sb-toast-fermer>{Icones.Svg("fermer", 20)}</button>");
    }
}

/// <summary>Clé TempData de la notification flottante.</summary>
public static class Toast
{
    public const string Cle = "sb:toast";
}
