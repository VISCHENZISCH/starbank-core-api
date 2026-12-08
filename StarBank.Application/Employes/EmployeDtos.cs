using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Employes;

[XmlRoot("Employe"), XmlType("Employe")]
public class EmployeDto
{
    public Guid Id { get; set; }
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public Role Role { get; set; }
    public bool Actif { get; set; }
    public bool DoitChangerMotDePasse { get; set; }

    internal static EmployeDto From(Employe e) => new()
    {
        Id = e.Id, Matricule = e.Matricule, Nom = e.Nom, Login = e.Login, Role = e.Role, Actif = e.Actif,
        DoitChangerMotDePasse = e.DoitChangerMotDePasse
    };
}

[XmlRoot("Employes")]
public class EmployeListeDto
{
    [XmlElement("Employe")]
    public List<EmployeDto> Elements { get; set; } = new();
}

[XmlRoot("NouvelEmploye")]
public class NouvelEmployeRequest
{
    [Required, StringLength(20)] public string Matricule { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Nom { get; set; } = string.Empty;
    [Required, StringLength(50)] public string Login { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 12)] public string MotDePasse { get; set; } = string.Empty;
    public Role Role { get; set; }
}

[XmlRoot("ChangementRole")]
public class ChangerRoleRequest
{
    public Role Role { get; set; }
}

[XmlRoot("Reinitialisation")]
public class ReinitialiserMotDePasseRequest
{
    [Required, StringLength(128, MinimumLength = 12)] public string NouveauMotDePasse { get; set; } = string.Empty;
}
