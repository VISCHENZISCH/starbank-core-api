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
    [XmlElement("Transaction")]
    public List<TransactionDto> Elements { get; set; } = new();
}

[XmlRoot("NouvelleTransaction")]
public class NouvelleTransactionRequest
{
    public TypeTransaction Type { get; set; }
    [Range(typeof(decimal), "0.01", "999999999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal Montant { get; set; }
    [StringLength(255)] public string Libelle { get; set; } = string.Empty;
    [Required] public Guid CompteSourceId { get; set; }
    /// <summary>Obligatoire pour un virement, interdit sinon.</summary>
    public Guid? CompteDestinationId { get; set; }
    // L'employé initiateur est l'utilisateur authentifié : il n'est pas lu dans la requête.
}

/// <summary>Rejet : motif de 20 à 500 caractères (après suppression des espaces de bord).</summary>
[XmlRoot("Rejet")]
public class RejeterTransactionRequest : IValidatableObject
{
    public const int MotifMin = 20;
    public const int MotifMax = 500;

    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte)
    {
        var longueur = Motif?.Trim().Length ?? 0;
        if (longueur is < MotifMin or > MotifMax)
            yield return new ValidationResult($"Le motif doit faire entre {MotifMin} et {MotifMax} caractères.", [nameof(Motif)]);
    }
}

/// <summary>Validation : le corps est facultatif, le motif aussi (500 caractères au plus).</summary>
[XmlRoot("Decision")]
public class ValiderTransactionRequest : IValidatableObject
{
    public const int MotifMax = 500;

    public string? Motif { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte)
    {
        if ((Motif?.Trim().Length ?? 0) > MotifMax)
            yield return new ValidationResult($"Le motif ne doit pas dépasser {MotifMax} caractères.", [nameof(Motif)]);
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
    /// <summary>« Prénom Nom » du titulaire du compte source.</summary>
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
