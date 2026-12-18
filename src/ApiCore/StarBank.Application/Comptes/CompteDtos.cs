using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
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
    public bool Bloque { get; set; }
    public Guid ClientId { get; set; }

    internal static CompteDto From(Compte c) => new()
    {
        Id = c.Id, NumeroCompte = c.NumeroCompte, Type = c.Type, Solde = c.Solde, Devise = c.Devise,
        DateOuverture = c.DateOuverture, Bloque = c.Bloque, ClientId = c.ClientId
    };
}

[XmlRoot("OuvertureCompte")]
public class OuvrirCompteRequest
{
    [Required] public Guid ClientId { get; set; }
    public TypeCompte Type { get; set; }
    [Required, RegularExpression("^[A-Z]{3}$", ErrorMessage = "Code devise ISO 4217 attendu (ex. XOF).")]
    public string Devise { get; set; } = "XOF";
}
