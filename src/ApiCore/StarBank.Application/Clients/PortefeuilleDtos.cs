using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Domain.Enums;

namespace StarBank.Application.Clients;

/// <summary>Qui suit combien de clients : les conseillers, et tout employé qui en garde après un départ ou un changement de rôle.</summary>
[XmlRoot("Portefeuilles")]
public class PortefeuillesDto
{
    /// <summary>Clients que personne ne suit (créés par un administrateur).</summary>
    public int SansConseiller { get; set; }

    [XmlElement("Portefeuille")]
    public List<PortefeuilleDto> Elements { get; set; } = [];
}

[XmlType("Portefeuille")]
public class PortefeuilleDto
{
    public Guid EmployeId { get; set; }
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public Role Role { get; set; }
    public bool Actif { get; set; }
    public int Clients { get; set; }
}

[XmlRoot("TransfertPortefeuille")]
public class TransfererPortefeuilleRequest : IValidatableObject
{
    /// <summary>Employé qui suit ces clients aujourd'hui ; absent pour les clients sans conseiller.</summary>
    public Guid? DeId { get; set; }

    [Required(ErrorMessage = "Le nouveau conseiller est obligatoire.")]
    public Guid? VersId { get; set; }

    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => Common.Motif.Verifier(Motif);
}

[XmlRoot("PortefeuilleTransfere")]
public class PortefeuilleTransfereDto
{
    /// <summary>Nombre de clients qui ont changé de conseiller.</summary>
    public int Clients { get; set; }
}
