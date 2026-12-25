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

    /// <summary>Libellé lisible de l'action, classé par l'API.</summary>
    public string Libelle { get; set; } = string.Empty;

    /// <summary>Décision irréversible, acte de sécurité, export, refus (403, 429) ou échec de connexion.</summary>
    public bool Sensible { get; set; }

    /// <summary>Motif saisi par l'employé. Absent sans motif, et toujours absent de l'export signé, dont l'empreinte ne le couvre pas.</summary>
    public string? Motif { get; set; }
}

[XmlRoot("JournalAudit")]
public class JournalAuditListeDto
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }

    /// <summary>Totaux de la période seule (depuis / jusqua), sans les autres filtres.</summary>
    public ResumeAuditDto Resume { get; set; } = new();

    [XmlElement("EntreeAudit")]
    public List<JournalAuditDto> Elements { get; set; } = new();
}

public class ResumeAuditDto
{
    public int Evenements { get; set; }
    public int Sensibles { get; set; }

    /// <summary>Résultats 4xx ou 5xx.</summary>
    public int Refuses { get; set; }

    /// <summary>Employés distincts à l'origine d'au moins un événement.</summary>
    public int Employes { get; set; }
}
