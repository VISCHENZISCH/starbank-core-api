using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Application.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Comptes;

[XmlRoot("Compte"), XmlType("Compte")]
public class CompteDto
{
    public Guid Id { get; set; }
    public string NumeroCompte { get; set; } = string.Empty;
    public TypeCompte Type { get; set; }
    public decimal Solde { get; set; }
    public string Devise { get; set; } = string.Empty;
    public DateTime DateOuverture { get; set; }

    /// <summary>Vrai : statut Bloque côté Conseil ; faux : Actif. Il n'y a pas de clôture côté API.</summary>
    public bool Bloque { get; set; }
    public Guid ClientId { get; set; }
    public string Intitule { get; set; } = string.Empty;

    /// <summary>Dépôt initial en espèces attendu au guichet ; absent quand rien n'est attendu.</summary>
    public decimal? DepotInitialAttendu { get; set; }

    /// <summary>Ouverture avec dépôt par virement : référence de la transaction créée.</summary>
    public string? ReferenceVirement { get; set; }

    /// <summary>Executee (sous le seuil de validation, déjà débité et crédité) ou EnAttente (en attente d'un comptable).</summary>
    public StatutTransaction? StatutVirement { get; set; }

    public bool ShouldSerializeDepotInitialAttendu() => DepotInitialAttendu.HasValue;
    public bool ShouldSerializeReferenceVirement() => ReferenceVirement is not null;
    public bool ShouldSerializeStatutVirement() => StatutVirement.HasValue;

    internal static CompteDto From(Compte c) => new()
    {
        Id = c.Id, NumeroCompte = c.NumeroCompte, Type = c.Type, Solde = c.Solde, Devise = c.Devise,
        DateOuverture = c.DateOuverture, Bloque = c.Bloque, ClientId = c.ClientId,
        Intitule = c.Intitule, DepotInitialAttendu = c.DepotInitialAttendu
    };
}

/// <summary>
/// Ouverture d'un compte pour un client du portefeuille. Le type Professionnel est réservé au client professionnel
/// et exige la référence d'un justificatif. Le dépôt initial est de 10 000 à 100 000 000 : en espèces, le compte reste à 0 avec un
/// dépôt attendu au guichet ; par virement, depuis un compte courant du même client, la transaction est saisie tout de suite.
/// </summary>
[XmlRoot("OuvertureCompte")]
public class OuvrirCompteRequest : IValidatableObject
{
    public const decimal DepotMinimum = 10_000m;
    public const decimal DepotMaximum = 100_000_000m;

    [Required] public Guid ClientId { get; set; }
    /// <summary>Nullable : un type absent est refusé (400) au lieu de valoir Courant par défaut.</summary>
    [Required] public TypeCompte? Type { get; set; }
    [Required, RegularExpression("^[A-Z]{3}$", ErrorMessage = "Code devise ISO 4217 attendu (ex. XOF).")]
    public string Devise { get; set; } = "XOF";

    [Required(AllowEmptyStrings = false), StringLength(60)] public string Intitule { get; set; } = string.Empty;
    public decimal DepotInitial { get; set; }

    /// <summary>Nullable : une origine absente est refusée (400).</summary>
    public OrigineDepot? Origine { get; set; }

    /// <summary>Numéro du compte à débiter, pour un virement.</summary>
    [StringLength(34)] public string? CompteSource { get; set; }

    /// <summary>Référence du justificatif (RCCM) : obligatoire pour un compte Professionnel.</summary>
    [StringLength(40)] public string? Justificatif { get; set; }

    /// <summary>De 20 à 500 caractères ; inscrit au journal d'audit.</summary>
    [Required(AllowEmptyStrings = false)] public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DepotInitial < DepotMinimum || DepotInitial > DepotMaximum || decimal.Round(DepotInitial, 2) != DepotInitial)
            yield return new ValidationResult($"Le dépôt initial doit être compris entre {DepotMinimum:0} et {DepotMaximum:0}.", [nameof(DepotInitial)]);
        if (Origine is null)
            yield return new ValidationResult("L'origine du dépôt (Especes ou Virement) est obligatoire.", [nameof(Origine)]);
        else if (Origine == OrigineDepot.Virement && string.IsNullOrWhiteSpace(CompteSource))
            yield return new ValidationResult("Le compte à débiter est obligatoire pour un virement.", [nameof(CompteSource)]);
        if (Type == TypeCompte.Professionnel && string.IsNullOrWhiteSpace(Justificatif))
            yield return new ValidationResult("Un compte professionnel exige la référence d'un justificatif (RCCM).", [nameof(Justificatif)]);
        foreach (var e in Common.Motif.Verifier(Motif)) yield return e;
    }
}
