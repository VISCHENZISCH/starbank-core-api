using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary><c>&lt;sb-icone nom="clients" taille="20" /&gt;</c> — icône au trait, couleur héritée.</summary>
[HtmlTargetElement("sb-icone", TagStructure = TagStructure.WithoutEndTag)]
public sealed class IconeTagHelper : TagHelper
{
    public string Nom { get; set; } = string.Empty;
    public int Taille { get; set; } = 20;
    public double Trait { get; set; } = Icones.TraitParDefaut;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = null;
        output.Content.SetHtmlContent(Icones.Svg(Nom, Taille, Trait));
    }
}
