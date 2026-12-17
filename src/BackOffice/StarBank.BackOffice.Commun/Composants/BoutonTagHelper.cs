using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

public enum VarianteBouton { Principal, Secondaire, Danger, DangerContour }

/// <summary>
/// Boutons de DESIGN.md §6–7 : principal (pilule orange, rond noir facultatif),
/// secondaire (contour), danger (rouge plein, décision irréversible) et danger-contour.
/// <c>&lt;sb-bouton variante="Principal" href="/x" icone="fleche"&gt;Texte&lt;/sb-bouton&gt;</c>.
/// Sans href : un &lt;button&gt; (type="button" par défaut). Les autres attributes sont recopiés.
/// </summary>
[HtmlTargetElement("sb-bouton")]
public sealed class BoutonTagHelper : TagHelper
{
    public VarianteBouton Variante { get; set; } = VarianteBouton.Principal;
    public string? Href { get; set; }
    public string Type { get; set; } = "button";

    /// <summary>Icône dans le rond noir du bouton principal (fleche, plus) ou devant le texte du secondaire.</summary>
    public string? Icone { get; set; }

    public bool Compact { get; set; }
    public bool Large { get; set; }
    public bool Gras { get; set; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var contenu = (await output.GetChildContentAsync()).GetContent();
        output.TagMode = TagMode.StartTagAndEndTag;

        if (Href is null)
        {
            output.TagName = "button";
            output.Attributes.SetAttribute("type", Type);
        }
        else
        {
            output.TagName = "a";
            output.Attributes.SetAttribute("href", Href);
        }

        var classes = new List<string>
        {
            Variante switch
            {
                VarianteBouton.Principal => "bp",
                VarianteBouton.Secondaire => "bo",
                VarianteBouton.Danger => "bd",
                _ => "bdo"
            },
            "tr"
        };
        var rondNoir = Variante == VarianteBouton.Principal && Icone is not null;
        if (rondNoir) classes.Add("bp--fleche");
        if (Compact) classes.Add("btn--compact");
        if (Large) classes.Add("bp--large");
        if (Gras) classes.Add("bp--800");
        if (output.Attributes.TryGetAttribute("class", out var existante)) classes.Add(existante.Value?.ToString() ?? "");
        output.Attributes.SetAttribute("class", string.Join(' ', classes.Where(c => c.Length > 0)));

        if (rondNoir)
        {
            var trait = Icone == "plus" ? 2.6 : 2.4;
            output.Content.SetHtmlContent($"{contenu}<span class=\"bp-rond\">{Icones.Svg(Icone!, 16, trait)}</span>");
        }
        else if (Icone is not null)
        {
            output.Content.SetHtmlContent($"{Icones.Svg(Icone, 16)}{contenu}");
        }
        else
        {
            output.Content.SetHtmlContent(contenu);
        }
    }
}
