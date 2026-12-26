using StarBank.BackOffice.Commun.Modules;
using System.Xml.Serialization;

namespace StarBank.BackOffice.Administration.ApiCore;

// Copies des contrats XML de l'API Core (routes api/admin et api/audit). Le back-office ne référence aucun projet de l'API :
// seul le format XML est partagé. Les valeurs facultatives sont lues en texte ou en type nul (absentes = nulles).

[XmlRoot("Statistiques")]
public sealed class StatistiquesXml
{
    public DateTime GenereLe { get; set; }
    public StatsEmployesXml Employes { get; set; } = new();
    public StatsClientsXml Clients { get; set; } = new();
    public StatsComptesXml Comptes { get; set; } = new();
    public StatsTransactionsXml Transactions { get; set; } = new();
    public StatsSecuriteXml Securite24h { get; set; } = new();

    /// <summary>Sessions ni fermées ni expirées (absent d'une API qui ne les compte pas encore).</summary>
    public int SessionsOuvertes { get; set; }
}

public sealed class StatsEmployesXml
{
    public int Total { get; set; }
    public int Actifs { get; set; }
    public int MotDePasseProvisoire { get; set; }

    [XmlArray("ParRole"), XmlArrayItem("Role")]
    public List<StatRoleXml> ParRole { get; set; } = [];
}

public sealed class StatRoleXml
{
    [XmlAttribute] public string Nom { get; set; } = string.Empty;
    [XmlAttribute] public int Total { get; set; }
    [XmlAttribute] public int Actifs { get; set; }
}

public sealed class StatsClientsXml
{
    public int Total { get; set; }
    public int Actifs { get; set; }
}

public sealed class StatsComptesXml
{
    public int Total { get; set; }
    public int Bloques { get; set; }

    [XmlArray("ParDevise"), XmlArrayItem("Devise")]
    public List<StatDeviseXml> ParDevise { get; set; } = [];
}

public sealed class StatDeviseXml
{
    [XmlAttribute] public string Code { get; set; } = string.Empty;
    [XmlAttribute] public int Comptes { get; set; }
    [XmlAttribute] public decimal Encours { get; set; }
}

public sealed class StatsTransactionsXml
{
    public int EnAttente { get; set; }
    public int Validees { get; set; }
    public int Rejetees { get; set; }
    public int Executees { get; set; }
    public int SaisiesAujourdhui { get; set; }
}

public sealed class StatsSecuriteXml
{
    public int ConnexionsReussies { get; set; }
    public int ConnexionsEchouees { get; set; }
    public int JetonsRefuses { get; set; }
    public int AccesInterdits { get; set; }
    public int LimitesAtteintes { get; set; }
    public int ErreursServeur { get; set; }
}

[XmlRoot("Sessions")]
public sealed class SessionsXml
{
    [XmlElement("Session")]
    public List<SessionXml> Elements { get; set; } = [];
}

public sealed class SessionXml
{
    public Guid Id { get; set; }
    public Guid EmployeId { get; set; }
    public string Login { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string AdresseIp { get; set; } = string.Empty;
    public DateTime OuverteLe { get; set; }
    public DateTime DerniereActivite { get; set; }
    public DateTime ExpireLe { get; set; }
    public bool Courante { get; set; }
}

[XmlRoot("Connexions")]
public sealed class ConnexionsXml
{
    [XmlArray("Jours"), XmlArrayItem("Jour")]
    public List<ConnexionsJourXml> Jours { get; set; } = [];

    [XmlArray("ComptesVises"), XmlArrayItem("Compte")]
    public List<CompteViseXml> ComptesVises { get; set; } = [];
}

public sealed class ConnexionsJourXml
{
    /// <summary>« 2026-12-24 ».</summary>
    public string Date { get; set; } = string.Empty;
    public int Reussies { get; set; }
    public int Refusees { get; set; }
    public int Bloquees { get; set; }
}

public sealed class CompteViseXml
{
    public string Login { get; set; } = string.Empty;
    public bool LoginExistant { get; set; }
    public int Refus { get; set; }
    public DateTime DernierRefus { get; set; }
}

[XmlRoot("EchecsConnexion")]
public sealed class EchecsConnexionXml
{
    public int TotalEchecs { get; set; }
    public int TotalBloquees { get; set; }

    [XmlArray("ParLogin"), XmlArrayItem("EchecLogin")]
    public List<EchecLoginXml> ParLogin { get; set; } = [];

    [XmlArray("ParAdresseIp"), XmlArrayItem("EchecAdresseIp")]
    public List<EchecAdresseIpXml> ParAdresseIp { get; set; } = [];
}

public sealed class EchecLoginXml
{
    public string Login { get; set; } = string.Empty;
    public bool LoginExistant { get; set; }
    public int Echecs { get; set; }
    public DateTime DerniereTentative { get; set; }
}

public sealed class EchecAdresseIpXml
{
    public string AdresseIp { get; set; } = string.Empty;
    public int Echecs { get; set; }
    public int Bloquees { get; set; }
    public int LoginsDistincts { get; set; }
    public DateTime DerniereTentative { get; set; }
}

[XmlRoot("JournalAudit")]
public sealed class JournalAuditXml
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }

    [XmlElement("EntreeAudit")]
    public List<EntreeAuditXml> Elements { get; set; } = [];

    /// <summary>Résumé de la période seule (sans les autres filtres).</summary>
    public ResumeAuditXml Resume { get; set; } = new();
}

public sealed class EntreeAuditXml
{
    public Guid Id { get; set; }
    public DateTime Horodatage { get; set; }
    public string? Login { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Ressource { get; set; } = string.Empty;
    public string AdresseIp { get; set; } = string.Empty;
    public string Resultat { get; set; } = string.Empty;
    public string? Libelle { get; set; }
    public bool Sensible { get; set; }
    public string? Motif { get; set; }
}

public sealed class ResumeAuditXml
{
    public int Evenements { get; set; }
    public int Sensibles { get; set; }
    public int Refuses { get; set; }
    public int Employes { get; set; }
}

[XmlRoot("Parametres")]
public sealed class ParametresXml
{
    [XmlElement("Parametre")]
    public List<ParametreXml> Elements { get; set; } = [];
}

public sealed class ParametreXml
{
    public string Categorie { get; set; } = string.Empty;
    public string Cle { get; set; } = string.Empty;
    public string Libelle { get; set; } = string.Empty;
    public string Valeur { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public SourceParametre Source { get; set; }
}

/// <summary>VerificationExportDto de l'API Core (réponse de POST api/admin/audit/export/verifier).</summary>
[XmlRoot("VerificationExport")]
public sealed class VerificationExportXml
{
    public bool Authentique { get; set; }
    public string Verdict { get; set; } = string.Empty;
    public bool ContenuIntact { get; set; }
    public bool EnregistreAuJournal { get; set; }
    public string? EmpreinteFichier { get; set; }
    public string EmpreinteRecalculee { get; set; } = string.Empty;
    public int NombreEntrees { get; set; }
    public DateTime? ExporteLe { get; set; }
    public string? ExportePar { get; set; }
    public string? Filtres { get; set; }
}
