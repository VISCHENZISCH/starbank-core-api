using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

public enum TonFenetre { Neutre, Accent, Danger }

/// <summary>
/// Fenêtre de confirmation (DESIGN.md §6) : voile, role="dialog" aria-modal, ombre flottante.
/// Rendue côté serveur (état porté par l'URL ou le POST) ; js/confirmation.js ne gère que
/// le focus et la touche Échap (qui suit le lien <see cref="FermerHref"/>).
/// </summary>
[HtmlTargetElement("sb-fenetre")]
public sealed class FenetreTagHelper : TagHelper
{
    public string Id { get; set; } = "fenetre";
    public string Titre { get; set; } = string.Empty;
    public string? SurTitre { get; set; }
    public TonFenetre Ton { get; set; } = TonFenetre.Neutre;
    public bool Large { get; set; }
    public bool Haute { get; set; }
    public bool Serree { get; set; }

    /// <summary>Lien de fermeture (croix en haut à droite et touche Échap).</summary>
    public string? FermerHref { get; set; }

    /// <summary>Icône de succès au-dessus du titre (fenêtre « Compte créé »).</summary>
    public bool Succes { get; set; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var corps = (await output.GetChildContentAsync()).GetContent();
        var idTitre = Id + "-t";

        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", Haute ? "voile voile--haut" : "voile");
        output.Attributes.SetAttribute("data-sb-fenetre", "");
        if (FermerHref is not null) output.Attributes.SetAttribute("data-sb-fermer", FermerHref);

        var classeSurTitre = Ton switch
        {
            TonFenetre.Danger => "sb-caption fenetre-surtitre--danger",
            TonFenetre.Accent => "sb-caption fenetre-surtitre--accent",
            _ => "sb-caption"
        };
        var tete = $"<h2 id=\"{Html.E(idTitre)}\" class=\"sb-h1\">{Html.E(Titre)}</h2>";
        if (SurTitre is not null) tete = $"<div class=\"sb-pile\"><p class=\"{classeSurTitre}\">{Html.E(SurTitre)}</p>{tete}</div>";
        // Succès : la coche et la croix sur la même ligne, le titre dessous.
        var coche = Succes ? $"<span class=\"fenetre-ok\">{Icones.Svg("coche", 22, 2.6)}</span>" : null;
        if (FermerHref is not null)
            tete = $"<div class=\"fenetre-tete\">{coche ?? tete}<a href=\"{Html.E(FermerHref)}\" class=\"ib ib--s2 tr\" aria-label=\"Fermer\">{Icones.Svg("fermer", 20)}</a></div>{(Succes ? tete : null)}";
        else tete = coche + tete;

        var classes = "fenetre" + (Large ? " fenetre--640" : "") + (Serree ? " fenetre--g16" : "");
        output.Content.SetHtmlContent(
            $"<div id=\"{Html.E(Id)}\" role=\"dialog\" aria-modal=\"true\" aria-labelledby=\"{Html.E(idTitre)}\" class=\"{classes}\" tabindex=\"-1\">{tete}{corps}</div>");
    }
}
