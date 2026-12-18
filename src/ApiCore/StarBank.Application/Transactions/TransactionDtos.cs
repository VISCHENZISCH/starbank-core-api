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
    public string? MotifRejet { get; set; }
    public Guid CompteSourceId { get; set; }
    public Guid? CompteDestinationId { get; set; }
    public Guid EmployeId { get; set; }

    internal static TransactionDto From(Transaction t) => new()
    {
        Id = t.Id, Reference = t.Reference, Type = t.Type, Montant = t.Montant, Libelle = t.Libelle,
        DateOperation = t.DateOperation, Statut = t.Statut, MotifRejet = t.MotifRejet,
        CompteSourceId = t.CompteSourceId, CompteDestinationId = t.CompteDestinationId, EmployeId = t.EmployeId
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

[XmlRoot("Rejet")]
public class RejeterTransactionRequest
{
    [Required, StringLength(500)] public string Motif { get; set; } = string.Empty;
}
