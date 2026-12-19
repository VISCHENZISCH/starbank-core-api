using System.Xml.Serialization;
using StarBank.Domain.Enums;

namespace StarBank.Application.Sessions;

[XmlRoot("Sessions")]
public class SessionListeDto
{
    [XmlElement("Session")]
    public List<SessionDto> Elements { get; set; } = new();
}

[XmlRoot("Session"), XmlType("Session")]
public class SessionDto
{
    public Guid Id { get; set; }
    public Guid EmployeId { get; set; }
    public string Login { get; set; } = string.Empty;
    public Role Role { get; set; }
    public string AdresseIp { get; set; } = string.Empty;
    public DateTime OuverteLe { get; set; }
    public DateTime DerniereActivite { get; set; }
    public DateTime ExpireLe { get; set; }

    /// <summary>Vrai pour la session de l'administrateur qui interroge.</summary>
    public bool Courante { get; set; }
}
