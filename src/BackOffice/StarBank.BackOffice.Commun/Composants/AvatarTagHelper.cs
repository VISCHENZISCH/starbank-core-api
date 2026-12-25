using Microsoft.AspNetCore.Razor.TagHelpers;

namespace StarBank.BackOffice.Commun.Composants;

/// <summary>
/// Image ronde d'une personne. Client : <c>&lt;sb-avatar nom="@c.Nom" /&gt;</c> (dessin tiré de son nom).
/// Employé : <c>&lt;sb-avatar employe="@e.Id" administrateur="@e.Admin" taille="64" /&gt;</c> (sa photo, son choix ou l'image de son statut).
/// Décorative : le nom ou le rôle est toujours écrit à côté.
/// </summary>
[HtmlTargetElement("sb-avatar", TagStructure = TagStructure.WithoutEndTag)]
public sealed class AvatarTagHelper : TagHelper
{
    public string? Nom { get; set; }
    public Guid? Employe { get; set; }

    /// <summary>L'employé est administrateur : son image par défaut est la personne en costume.</summary>
    public bool Administrateur { get; set; }

    /// <summary>40 (défaut), 48, 64 ou 112 px.</summary>
    public int Taille { get; set; } = 40;

    /// <summary>Adresse de l'image d'un employé, servie par le back-office.</summary>
    public static string Url(Guid employe, bool administrateur = false) => $"/avatars/{employe}{(administrateur ? "?administrateur=true" : "")}";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "img";
        output.TagMode = TagMode.SelfClosing;
        output.Attributes.SetAttribute("class", Taille == 40 ? "avatar" : $"avatar avatar--{Taille}");
        output.Attributes.SetAttribute("src", Employe is { } id ? Url(id, Administrateur) : Dessins.PourNom(Nom ?? string.Empty).Url);
        output.Attributes.SetAttribute("alt", "");
        output.Attributes.SetAttribute("width", Taille);
        output.Attributes.SetAttribute("height", Taille);
    }
}
