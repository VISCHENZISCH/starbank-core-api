using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// <c>&lt;sb-recherche libelle="Rechercher un client" indication="Nom ou n° client…" /&gt;</c> — barre de recherche unique du back-office :
/// une pilule et son bouton rond, qui envoie le formulaire où elle est posée. Le texte saisi part dans le paramètre <c>q</c>.
/// </summary>
[HtmlTargetElement("sb-recherche", TagStructure = TagStructure.WithoutEndTag)]
public sealed class RechercheTagHelper : TagHelper
{
    /// <summary>Identifiant du champ, quand htmx l'écoute.</summary>
    public string? Champ { get; set; }
    /// <summary>Ce que l'on recherche, lu par les lecteurs d'écran.</summary>
    public string Libelle { get; set; } = "Rechercher";
    public string Indication { get; set; } = "Rechercher";
    public string? Valeur { get; set; }
    public int? LongueurMax { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        var classe = output.Attributes.TryGetAttribute("class", out var existante) ? $"rech {existante.Value}" : "rech";
        output.Attributes.SetAttribute("class", classe);
        var id = Champ is null ? "" : $" id=\"{Html.E(Champ)}\"";
        var valeur = string.IsNullOrEmpty(Valeur) ? "" : $" value=\"{Html.E(Valeur)}\"";
        var max = LongueurMax is { } n ? $" maxlength=\"{n}\"" : "";
        output.Content.SetHtmlContent(
            $"<input{id} type=\"search\" name=\"q\"{valeur} aria-label=\"{Html.E(Libelle)}\" placeholder=\"{Html.E(Indication)}\"{max} autocomplete=\"off\">" +
            $"<button type=\"submit\" class=\"rech-bouton tr\" aria-label=\"Lancer la recherche\">{Icones.Svg("recherche", 20)}</button>");
    }
}
