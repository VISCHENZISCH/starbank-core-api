using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Transactions;

[XmlRoot("Transaction"), XmlType("Transaction")]
public class TransactionDto
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = string.Empty;
    public TypeTransaction Type { get; set; }
    public decimal Montant { get; set; }
    public string Libelle { get; set; } = string.Empty;
    public DateTime DateOperation { get; set; }
    public StatutTransaction Statut { get; set; }
    /// <summary>Motif de la décision (obligatoire pour un rejet, facultatif pour une validation) ; null tant qu'elle n'est pas prise.</summary>
    public string? Motif { get; set; }
    public Guid CompteSourceId { get; set; }
    public Guid? CompteDestinationId { get; set; }
    public Guid EmployeId { get; set; }
    public Guid? DecideParId { get; set; }
    public DateTime? DecideLe { get; set; }

    internal static TransactionDto From(Transaction t) => new()
    {
        Id = t.Id, Reference = t.Reference, Type = t.Type, Montant = t.Montant, Libelle = t.Libelle,
        DateOperation = t.DateOperation, Statut = t.Statut, Motif = t.MotifDecision,
        CompteSourceId = t.CompteSourceId, CompteDestinationId = t.CompteDestinationId, EmployeId = t.EmployeId,
        DecideParId = t.DecideParId, DecideLe = t.DecideLe
    };
}

[XmlRoot("Transactions")]
public class TransactionListeDto
{
    /// <summary>Nombre de transactions du compte, toutes pages comprises.</summary>
    [XmlAttribute] public int Total { get; set; }
    [XmlAttribute] public int Page { get; set; }
    [XmlAttribute] public int Taille { get; set; }

    [XmlElement("Transaction")]
    public List<TransactionDto> Elements { get; set; } = new();
}

[XmlRoot("NouvelleTransaction")]
public class NouvelleTransactionRequest : IValidatableObject
{
    /// <summary>Nullable : un type absent est refusé (400) au lieu de valoir Depot par défaut.</summary>
    [Required] public TypeTransaction? Type { get; set; }
    [Range(typeof(decimal), "0.01", "999999999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal Montant { get; set; }
    [StringLength(255)] public string Libelle { get; set; } = string.Empty;
    [Required] public Guid CompteSourceId { get; set; }
    /// <summary>Compte crédité, par son identifiant ou par son numéro (avec le nom du bénéficiaire) : l'un des deux est obligatoire.</summary>
    public Guid? CompteDestinationId { get; set; }
    [StringLength(20)] public string? NumeroCompteDestination { get; set; }
    /// <summary>Nom du titulaire tel que le client le donne : il doit correspondre au compte crédité.</summary>
    [StringLength(201)] public string? NomBeneficiaire { get; set; }
    /// <summary>Clé d'idempotence : un second envoi avec la même clé renvoie le même virement.</summary>
    public Guid? Cle { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte)
    {
        if (decimal.Round(Montant, 2) != Montant)
            yield return new ValidationResult("Le montant ne peut pas avoir plus de deux décimales.", [nameof(Montant)]);
        if (CompteDestinationId is not null && !string.IsNullOrWhiteSpace(NumeroCompteDestination))
            yield return new ValidationResult("Indiquez le compte à créditer par son identifiant ou par son numéro, pas les deux.", [nameof(NumeroCompteDestination)]);
        if (!string.IsNullOrWhiteSpace(NumeroCompteDestination) && string.IsNullOrWhiteSpace(NomBeneficiaire))
            yield return new ValidationResult("Le nom du bénéficiaire est obligatoire avec un numéro de compte.", [nameof(NomBeneficiaire)]);
    }
    // L'employé initiateur est l'utilisateur authentifié : il n'est pas lu dans la requête.
}

/// <summary>Rejet : motif de 20 à 500 caractères (après suppression des espaces de bord).</summary>
[XmlRoot("Rejet")]
public class RejeterTransactionRequest : IValidatableObject
{
    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => Common.Motif.Verifier(Motif);
}

/// <summary>Validation : le corps est facultatif, le motif aussi (500 caractères au plus).</summary>
[XmlRoot("Decision")]
public class ValiderTransactionRequest : IValidatableObject
{
    public string? Motif { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte)
    {
        if (Common.Motif.Nettoyer(Motif)?.Length > Common.Motif.Max)
            yield return new ValidationResult($"Le motif ne doit pas dépasser {Common.Motif.Max} caractères.", [nameof(Motif)]);
    }
}

/// <summary>Une transaction à valider ou à rejeter, avec de quoi la reconnaître sans autre appel.</summary>
[XmlType("TransactionEnAttente")]
public class TransactionEnAttenteDto
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = string.Empty;
    /// <summary>Numéro du compte source.</summary>
    public string NumeroCompte { get; set; } = string.Empty;
    /// <summary>Titulaire du compte source : « Prénom Nom », ou la raison sociale d'un professionnel.</summary>
    public string Client { get; set; } = string.Empty;
    public TypeTransaction Type { get; set; }
    public decimal Montant { get; set; }
    /// <summary>Numéro du compte bénéficiaire d'un virement ; absent pour un dépôt ou un retrait.</summary>
    public string? NumeroCompteDestination { get; set; }
    /// <summary>Titulaire du compte bénéficiaire d'un virement (raison sociale pour un professionnel) ; absent sinon.</summary>
    public string? ClientDestination { get; set; }
    /// <summary>Libellé de l'opération ; au guichet, il dit si c'est le cumul du jour qui a dépassé le seuil.</summary>
    public string Libelle { get; set; } = string.Empty;
    /// <summary>Motif donné à la saisie (obligatoire au guichet au-delà du seuil) ; absent sinon.</summary>
    public string? MotifSaisie { get; set; }
    /// <summary>Identifiant de connexion de l'employé qui a saisi l'opération.</summary>
    public string SaisiePar { get; set; } = string.Empty;
    public DateTime SaisieLe { get; set; }
}

[XmlRoot("TransactionsEnAttente")]
public class TransactionsEnAttenteDto
{
    [XmlElement("TransactionEnAttente")]
    public List<TransactionEnAttenteDto> Elements { get; set; } = new();
}

/// <summary>Une transaction décidée (validée ou rejetée), avec l'auteur de la décision.</summary>
[XmlRoot("DecisionTransaction"), XmlType("DecisionTransaction")]
public class DecisionTransactionDto : TransactionEnAttenteDto
{
    public StatutTransaction Statut { get; set; }
    /// <summary>Identifiant de connexion du comptable qui a décidé.</summary>
    public string DecidePar { get; set; } = string.Empty;
    public DateTime DecideLe { get; set; }
    public string? Motif { get; set; }
}

/// <summary>Chiffres de la période seule : ni le statut ni la recherche n'y changent rien.</summary>
public class ResumeDecisionsDto
{
    public int Decisions { get; set; }
    public int Validees { get; set; }
    public int Rejetees { get; set; }
    public decimal MontantValide { get; set; }
}

[XmlRoot("PageDecisions")]
public class PageDecisionsDto
{
    [XmlElement("Decision")]
    public List<DecisionTransactionDto> Elements { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }
    public ResumeDecisionsDto Resume { get; set; } = new();
}

/// <summary>Une opération d'espèces exécutée au guichet sous le seuil, sans validation.</summary>
[XmlType("OperationExecutee")]
public class OperationExecuteeDto
{
    public string Reference { get; set; } = string.Empty;
    public string NumeroCompte { get; set; } = string.Empty;
    public string Client { get; set; } = string.Empty;
    public TypeTransaction Type { get; set; }
    public decimal Montant { get; set; }
    /// <summary>Identifiant de connexion du guichetier.</summary>
    public string SaisiePar { get; set; } = string.Empty;
    public DateTime SaisieLe { get; set; }
}

/// <summary>Totaux de la période, sur toutes les opérations exécutées.</summary>
public class ResumeExecuteesDto
{
    public int Depots { get; set; }
    public decimal MontantDepots { get; set; }
    public int Retraits { get; set; }
    public decimal MontantRetraits { get; set; }
}

[XmlRoot("OperationsExecutees")]
public class OperationsExecuteesDto
{
    public ResumeExecuteesDto Resume { get; set; } = new();

    [XmlArray("Elements"), XmlArrayItem("Operation")]
    public List<OperationExecuteeDto> Elements { get; set; } = new();
}
