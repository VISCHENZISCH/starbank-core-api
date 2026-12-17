using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

public enum StatutPastille { Ok, Attente, Erreur, Contour, Info }

/// <summary>
/// Puce de statut (DESIGN.md §6) : Actif / Validée = Ok, En attente = Attente,
/// Gelé / Rejetée = Erreur, Sans accès = Contour. Info = étiquette neutre à contour.
/// </summary>
[HtmlTargetElement("sb-pastille")]
public sealed class PastilleTagHelper : TagHelper
{
    public StatutPastille Statut { get; set; } = StatutPastille.Contour;
    public bool Point { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "span";
        var classe = Statut switch
        {
            StatutPastille.Ok => "pastille--ok",
            StatutPastille.Attente => "pastille--attente",
            StatutPastille.Erreur => "pastille--err",
            StatutPastille.Info => "pastille--info",
            _ => "pastille--contour"
        };
        var autres = output.Attributes.TryGetAttribute("class", out var a) ? " " + a.Value : "";
        output.Attributes.SetAttribute("class", $"pastille {classe}{autres}");
        if (Point) output.PreContent.SetHtmlContent("<span class=\"pastille-point\"></span>");
    }

    /// <summary>Correspondance libellé → statut utilisée dans les tableaux.</summary>
    public static StatutPastille Depuis(string libelle) => libelle switch
    {
        "Actif" or "Validée" => StatutPastille.Ok,
        "En attente" => StatutPastille.Attente,
        "Gelé" or "Rejetée" => StatutPastille.Erreur,
        _ => StatutPastille.Contour
    };
}
