using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Html;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Champ de saisie de DESIGN.md §6 (.fld : hauteur 54, rayon 10, anneau or au focus),
/// avec libellé, aide, message de validation serveur et aria-invalid.
/// <c>&lt;sb-champ for="Identifiant" libelle="Identifiant employé" mono placeholder="ex. conseiller.02" /&gt;</c>
/// </summary>
[HtmlTargetElement("sb-champ", TagStructure = TagStructure.WithoutEndTag)]
public sealed class ChampTagHelper(IHtmlGenerator generateur) : TagHelper
{
    [HtmlAttributeName("for")] public ModelExpression For { get; set; } = default!;
    public string Libelle { get; set; } = string.Empty;

    /// <summary>text (défaut), password, textarea, email, tel, date, numeric.</summary>
    public string Type { get; set; } = "text";
    public string? Aide { get; set; }
    public string? Placeholder { get; set; }
    public string? Autocomplete { get; set; }
    public string? Suffixe { get; set; }
    public bool Mono { get; set; }
    public bool Facultatif { get; set; }
    public int Lignes { get; set; } = 3;

    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        // Razor transmet une chaîne vide quand l'expression vaut null : c'est une absence d'aide.
        if (string.IsNullOrEmpty(Aide)) Aide = null;
        var nom = For.Name;
        var id = TagBuilder.CreateSanitizedId(ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(nom), "_");
        var enErreur = ViewContext.ViewData.ModelState.TryGetValue(
            ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(nom), out var etat) && etat.Errors.Count > 0;
        var idAide = id + "-aide";
        var idErreur = id + "-err";

        var attributs = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["class"] = Suffixe is null
                ? "fld tr" + (Mono ? " fld--mono" : "")
                : null,
            ["placeholder"] = Placeholder,
            ["autocomplete"] = Autocomplete,
            ["aria-describedby"] = string.Join(' ', new[] { Aide is null ? null : idAide, enErreur ? idErreur : null }.Where(x => x is not null)) is { Length: > 0 } d ? d : null,
            ["aria-invalid"] = enErreur ? "true" : null,
        };
        if (Type == "numeric") attributs["inputmode"] = "numeric";
        foreach (var a in output.Attributes) attributs[a.Name] = a.Value;
        var propres = attributs.Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value);

        TagBuilder saisie = Type switch
        {
            "password" => generateur.GeneratePassword(ViewContext, For.ModelExplorer, nom, null, propres),
            "textarea" => generateur.GenerateTextArea(ViewContext, For.ModelExplorer, nom, Lignes, 0, propres),
            _ => generateur.GenerateTextBox(ViewContext, For.ModelExplorer, nom, For.Model, null, propres)
        };
        if (Type is "email" or "tel" or "date") saisie.MergeAttribute("type", Type, replaceExisting: true);

        var contenu = new HtmlContentBuilder();
        var libelle = new TagBuilder("label");
        libelle.AddCssClass("champ-libelle");
        libelle.Attributes["for"] = id;
        libelle.InnerHtml.Append(Libelle);
        if (Facultatif)
        {
            libelle.InnerHtml.AppendHtml(" <span class=\"champ-libelle-opt\">(facultatif)</span>");
        }
        contenu.AppendHtml(libelle);

        if (Suffixe is null)
        {
            contenu.AppendHtml(saisie);
        }
        else
        {
            var enveloppe = new TagBuilder("div");
            enveloppe.AddCssClass("fw tr fw--montant");
            enveloppe.InnerHtml.AppendHtml(saisie);
            var suffixe = new TagBuilder("span");
            suffixe.AddCssClass("fw-suffixe");
            suffixe.InnerHtml.Append(Suffixe);
            enveloppe.InnerHtml.AppendHtml(suffixe);
            contenu.AppendHtml(enveloppe);
        }

        if (Aide is not null)
        {
            var aide = new TagBuilder("p");
            aide.AddCssClass(enErreur ? "champ-aide champ-aide--err" : "champ-aide");
            aide.Attributes["id"] = idAide;
            aide.InnerHtml.Append(Aide);
            contenu.AppendHtml(aide);
        }

        var message = generateur.GenerateValidationMessage(ViewContext, For.ModelExplorer, nom, null, "p",
            new { id = idErreur, @class = "champ-erreur", role = "alert" });
        // Quand l'aide décrit déjà la règle, on n'affiche pas deux fois la même erreur.
        if (!(enErreur && Aide is not null)) contenu.AppendHtml(message);

        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.Clear();
        output.Attributes.SetAttribute("class", "champ");
        output.Content.SetHtmlContent(contenu);
    }
}
