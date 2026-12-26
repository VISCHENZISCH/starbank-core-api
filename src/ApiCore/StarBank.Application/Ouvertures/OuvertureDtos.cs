using System.Globalization;
using System.Xml.Serialization;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Ouvertures;

/// <summary>Demande d'ouverture de compte en attente. Rien n'est vérifié : ce sont les déclarations du demandeur.</summary>
[XmlRoot("DemandeOuverture"), XmlType("DemandeOuverture")]
public class DemandeOuvertureDto
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Pays { get; set; } = string.Empty;
    public Civilite? Civilite { get; set; }
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd.</summary>
    public string? DateNaissance { get; set; }
    public string Email { get; set; } = string.Empty;

    /// <summary>Chiffres seulement, indicatif compris s'il a été saisi.</summary>
    public string Telephone { get; set; } = string.Empty;
    public string Ville { get; set; } = string.Empty;
    public DateTime Recue { get; set; }

    public bool ShouldSerializeCivilite() => Civilite.HasValue;

    internal static DemandeOuvertureDto From(DemandeOuverture d) => new()
    {
        Id = d.Id, Reference = d.Reference, Pays = d.Pays, Civilite = d.Civilite, Prenom = d.Prenom, Nom = d.Nom,
        DateNaissance = d.DateNaissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Email = d.Email, Telephone = d.Telephone, Ville = d.Ville, Recue = DateTime.SpecifyKind(d.RecueLe, DateTimeKind.Utc)
    };
}

[XmlRoot("DemandesOuverture")]
public class DemandesOuvertureDto
{
    /// <summary>Demandes en attente, y compris celles qui ne sont pas dans la liste.</summary>
    public int Total { get; set; }

    [XmlArray("Demandes"), XmlArrayItem("DemandeOuverture")]
    public List<DemandeOuvertureDto> Demandes { get; set; } = [];
}

[XmlRoot("NombreOuvertures")]
public class NombreOuverturesDto
{
    public int Nombre { get; set; }
}
