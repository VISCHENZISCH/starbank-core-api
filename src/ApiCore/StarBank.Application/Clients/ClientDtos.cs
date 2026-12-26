using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Xml.Serialization;
using StarBank.Application.Comptes;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Clients;

[XmlRoot("Client"), XmlType("Client")]
public class ClientDto
{
    public Guid Id { get; set; }
    public string NumeroClient { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Prenom { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Telephone { get; set; } = string.Empty;
    public DateTime DateCreation { get; set; }
    public bool Actif { get; set; }
    public Guid? ConseillerId { get; set; }
    public TypeClient Type { get; set; }
    public TypePiece? TypePiece { get; set; }

    /// <summary>4 derniers caractères du numéro de pièce ; l'empreinte n'est jamais renvoyée.</summary>
    public string? PieceFin { get; set; }

    public bool ShouldSerializeTypePiece() => TypePiece.HasValue;

    /// <summary>Renseigné uniquement sur le détail d'un client.</summary>
    [XmlArray("Comptes"), XmlArrayItem("Compte")]
    public List<CompteDto>? Comptes { get; set; }

    internal static ClientDto From(Client c, bool avecComptes = false) => new()
    {
        Id = c.Id, NumeroClient = c.NumeroClient, Nom = c.Nom, Prenom = c.Prenom, Email = c.Email,
        Telephone = c.Telephone, DateCreation = c.DateCreation, Actif = c.Actif, ConseillerId = c.ConseillerId,
        Type = c.Type, TypePiece = c.TypePiece, PieceFin = c.PieceFin,
        Comptes = avecComptes ? c.Comptes.OrderBy(x => x.DateOuverture).Select(CompteDto.From).ToList() : null
    };
}

[XmlRoot("Clients")]
public class ClientListeDto
{
    /// <summary>Nombre de clients de la portée, toutes pages comprises.</summary>
    [XmlAttribute] public int Total { get; set; }
    [XmlAttribute] public int Page { get; set; }
    [XmlAttribute] public int Taille { get; set; }

    [XmlElement("Client")]
    public List<ClientDto> Elements { get; set; } = new();
}

[XmlRoot("NouveauClient")]
public class NouveauClientRequest : IValidatableObject
{
    /// <summary>Nom de famille, ou raison sociale d'un client professionnel.</summary>
    [Required, StringLength(100)] public string Nom { get; set; } = string.Empty;

    /// <summary>Facultative ; ignorée pour un professionnel.</summary>
    public Civilite? Civilite { get; set; }

    /// <summary>Obligatoire pour un particulier, facultatif (vide) pour un professionnel.</summary>
    [StringLength(100)] public string? Prenom { get; set; }
    [EmailAddress, StringLength(255)] public string? Email { get; set; }
    [Phone, StringLength(20)] public string? Telephone { get; set; }
    [StringLength(200)] public string? Adresse { get; set; }

    /// <summary>yyyy-MM-dd, dans le passé ; facultative.</summary>
    [StringLength(10)] public string? DateNaissance { get; set; }

    /// <summary>Registre du commerce : obligatoire pour un client professionnel.</summary>
    [StringLength(40)] public string? Rccm { get; set; }
    public Guid? ConseillerId { get; set; }

    /// <summary>Particulier par défaut.</summary>
    public TypeClient Type { get; set; } = TypeClient.Particulier;

    /// <summary>Pièce d'identité (obligatoire pour un particulier) : TypePiece et NumeroPiece vont ensemble ; le numéro n'est jamais conservé (empreinte seulement).</summary>
    public TypePiece? TypePiece { get; set; }
    [StringLength(40)] public string? NumeroPiece { get; set; }

    /// <summary>Un client possède au moins un compte (1..*) : il est ouvert à la création. Professionnel si et seulement si le client est professionnel.</summary>
    public TypeCompte TypeComptePrincipal { get; set; } = TypeCompte.Courant;
    [Required, RegularExpression("^XOF$", ErrorMessage = "Seul le franc CFA (XOF) est géré.")] public string Devise { get; set; } = "XOF";

    /// <summary>
    /// Demande d'ouverture venue du site : elle est acceptée avec la création, l'accès en ligne est ouvert et le client reçoit
    /// par e-mail son numéro et son code d'activation. Particulier avec adresse e-mail seulement.
    /// </summary>
    public Guid? DemandeId { get; set; }

    public DateOnly? DateNaissanceLue() =>
        DateOnly.TryParseExact(DateNaissance?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var e in ValidationPiece.Verifier(TypePiece, NumeroPiece, nameof(NumeroPiece))) yield return e;
        if (Type == TypeClient.Particulier && string.IsNullOrWhiteSpace(Prenom))
            yield return new ValidationResult("Le prénom est obligatoire pour un particulier.", [nameof(Prenom)]);
        if (!string.IsNullOrWhiteSpace(DateNaissance))
        {
            if (DateNaissanceLue() is not { } d || d.Year < 1900 || d > DateOnly.FromDateTime(DateTime.UtcNow))
                yield return new ValidationResult("La date de naissance doit être une date passée au format yyyy-MM-dd.", [nameof(DateNaissance)]);
        }
    }
}

/// <summary>
/// Identité, conseiller et état d'un client. Le téléphone et l'e-mail n'y sont pas : ils ne changent que par
/// PUT api/clients/{id}/coordonnees, qui contrôle les doublons et avertit l'ancienne adresse.
/// </summary>
[XmlRoot("ModificationClient")]
public class ModifierClientRequest : IValidatableObject
{
    [Required, StringLength(100)] public string Nom { get; set; } = string.Empty;

    /// <summary>Obligatoire pour un particulier, facultatif pour un professionnel (422 PrenomRequis sinon).</summary>
    [StringLength(100)] public string? Prenom { get; set; }
    public Guid? ConseillerId { get; set; }

    /// <summary>Nullable : un état absent est refusé (400) au lieu de réactiver le client.</summary>
    [Required] public bool? Actif { get; set; }

    /// <summary>De 20 à 500 caractères ; inscrit au journal d'audit.</summary>
    [Required(AllowEmptyStrings = false)] public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => Common.Motif.Verifier(Motif);
}

/// <summary>Numéro de pièce : 5 à 30 caractères une fois normalisé (Trim, majuscules, sans espaces ni tirets).</summary>
internal static class ValidationPiece
{
    public const int Min = Texte.PieceMin;
    public const int Max = Texte.PieceMax;

    /// <summary>Type et numéro vont ensemble (tous deux présents ou tous deux absents).</summary>
    public static IEnumerable<ValidationResult> Verifier(TypePiece? type, string? numero, string champNumero)
    {
        var normalise = Texte.NumeroPiece(numero);
        var numeroPresent = normalise.Length > 0;
        if (type is not null != numeroPresent)
            yield return new ValidationResult("Le type et le numéro de la pièce vont ensemble.", [champNumero]);
        else if (numeroPresent && (normalise.Length < Min || normalise.Length > Max))
            yield return new ValidationResult($"Le numéro de pièce doit compter de {Min} à {Max} caractères.", [champNumero]);
    }
}

[XmlRoot("PieceClient")]
public class PieceClientRequest : IValidatableObject
{
    /// <summary>Nullable : un type omis est refusé (400) au lieu de valoir CarteIdentite par défaut.</summary>
    public TypePiece? Type { get; set; }
    public string Numero { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        Type is null && string.IsNullOrWhiteSpace(Numero)
            ? [new ValidationResult("Le type et le numéro de la pièce sont obligatoires.", [nameof(Type), nameof(Numero)])]
            : ValidationPiece.Verifier(Type, Numero, nameof(Numero));
}
