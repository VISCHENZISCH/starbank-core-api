using System.Xml.Serialization;
using StarBank.Domain.Entities;

namespace StarBank.Application.Audit;

[XmlRoot("EntreeAudit"), XmlType("EntreeAudit")]
public class JournalAuditDto
{
    public Guid Id { get; set; }
    public DateTime Horodatage { get; set; }
    public Guid? EmployeId { get; set; }
    public string? Login { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Ressource { get; set; } = string.Empty;
    public string AdresseIp { get; set; } = string.Empty;
    public string Resultat { get; set; } = string.Empty;
}

[XmlRoot("JournalAudit")]
public class JournalAuditListeDto
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }

    [XmlElement("EntreeAudit")]
    public List<JournalAuditDto> Elements { get; set; } = new();
}
