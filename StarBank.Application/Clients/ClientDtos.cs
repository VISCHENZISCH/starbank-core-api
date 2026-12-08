using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Application.Comptes;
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

    /// <summary>Renseigné uniquement sur le détail d'un client.</summary>
    [XmlArray("Comptes"), XmlArrayItem("Compte")]
    public List<CompteDto>? Comptes { get; set; }

    internal static ClientDto From(Client c, bool avecComptes = false) => new()
    {
        Id = c.Id, NumeroClient = c.NumeroClient, Nom = c.Nom, Prenom = c.Prenom, Email = c.Email,
        Telephone = c.Telephone, DateCreation = c.DateCreation, Actif = c.Actif, ConseillerId = c.ConseillerId,
        Comptes = avecComptes ? c.Comptes.OrderBy(x => x.DateOuverture).Select(CompteDto.From).ToList() : null
    };
}

[XmlRoot("Clients")]
public class ClientListeDto
{
    [XmlElement("Client")]
    public List<ClientDto> Elements { get; set; } = new();
}

[XmlRoot("NouveauClient")]
public class NouveauClientRequest
{
    [Required, StringLength(100)] public string Nom { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Prenom { get; set; } = string.Empty;
    [EmailAddress, StringLength(255)] public string? Email { get; set; }
    [Phone, StringLength(20)] public string? Telephone { get; set; }
    public Guid? ConseillerId { get; set; }

    /// <summary>Un client possède au moins un compte (1..*) : il est ouvert à la création.</summary>
    public TypeCompte TypeComptePrincipal { get; set; } = TypeCompte.Courant;
    [Required, RegularExpression("^[A-Z]{3}$")] public string Devise { get; set; } = "XOF";
}

[XmlRoot("ModificationClient")]
public class ModifierClientRequest
{
    [Required, StringLength(100)] public string Nom { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Prenom { get; set; } = string.Empty;
    [EmailAddress, StringLength(255)] public string? Email { get; set; }
    [Phone, StringLength(20)] public string? Telephone { get; set; }
    public Guid? ConseillerId { get; set; }
    public bool Actif { get; set; } = true;
}
