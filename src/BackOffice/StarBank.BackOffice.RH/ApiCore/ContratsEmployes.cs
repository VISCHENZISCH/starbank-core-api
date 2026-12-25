using System.Xml.Serialization;

namespace StarBank.BackOffice.RH.ApiCore;

// Copies des contrats XML de l'API Core (StarBank.Application.Employes).
// Le back-office ne référence aucun projet de l'API : seul le format XML est partagé.

[XmlRoot("Employe")]
public sealed class EmployeXml
{
    public Guid Id { get; set; }
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;

    /// <summary>Guichetier, Conseiller, Comptable, RH ou Administrateur (nom de l'énumération Role de l'API).</summary>
    public string Role { get; set; } = string.Empty;
    public bool Actif { get; set; }
    public bool DoitChangerMotDePasse { get; set; }
    public DateTime CreeLe { get; set; }
    public DateTime? DerniereConnexion { get; set; }

    /// <summary>Adresse de la dernière connexion ; l'élément est omis quand elle est nulle.</summary>
    public string? DerniereAdresseIp { get; set; }

    /// <summary>Adresse professionnelle ; l'élément est omis quand elle est nulle.</summary>
    public string? Email { get; set; }
    public bool SecondFacteurActif { get; set; }
    public bool SecondFacteurBloque { get; set; }
}

[XmlRoot("Employes")]
public sealed class EmployesXml
{
    [XmlElement("Employe")]
    public List<EmployeXml> Elements { get; set; } = [];
}

[XmlRoot("Journal")]
public sealed class JournalXml
{
    [XmlElement("Entree")]
    public List<EntreeJournalXml> Entrees { get; set; } = [];
}

public sealed class EntreeJournalXml
{
    public DateTime Horodatage { get; set; }
    public string Auteur { get; set; } = string.Empty;

    /// <summary>Méthode et route de l'appel (« POST api/employes/{id:guid}/desactiver »).</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Code HTTP de la réponse.</summary>
    public string Resultat { get; set; } = string.Empty;
    public string? Motif { get; set; }
}

[XmlRoot("NouvelEmploye")]
public sealed class NouvelEmployeRequete
{
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public string? Email { get; set; }

    /// <summary>Absent : l'API envoie un lien à l'adresse e-mail.</summary>
    public string? MotDePasse { get; set; }
    public string Role { get; set; } = string.Empty;
}

[XmlRoot("ChangementEtat")]
public sealed class ChangementEtatRequete
{
    public string Motif { get; set; } = string.Empty;
}

[XmlRoot("ChangementRole")]
public sealed class ChangementRoleRequete
{
    public string Role { get; set; } = string.Empty;
    public string Motif { get; set; } = string.Empty;
}

[XmlRoot("ModificationCourriel")]
public sealed class ModificationCourrielRequete
{
    /// <summary>Absent : l'adresse est retirée.</summary>
    public string? Email { get; set; }
    public string Motif { get; set; } = string.Empty;
}

[XmlRoot("Reinitialisation")]
public sealed class ReinitialisationRequete
{
    public string NouveauMotDePasse { get; set; } = string.Empty;
    public string Motif { get; set; } = string.Empty;
}
