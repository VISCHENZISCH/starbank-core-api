using System.Xml.Serialization;

namespace StarBank.BackOffice.Conseil.ApiCore;

// Copies des contrats XML de l'API Core (routes api/conseillers, api/clients, api/comptes, api/demandes-acces).
// Le back-office ne référence aucun projet de l'API : seul le format XML est partagé. Les énumérations, dates et heures
// sont lues en texte (une valeur inconnue ou absente ne fait pas échouer toute la lecture) ; les éléments absents restent nuls.

public sealed class ClientResumeXml
{
    public Guid Id { get; set; }
    public string? Prenom { get; set; }
    public string Nom { get; set; } = string.Empty;

    /// <summary>Particulier ou Professionnel.</summary>
    public string Type { get; set; } = string.Empty;
    public string NumeroClient { get; set; } = string.Empty;
    public int NombreComptes { get; set; }
    public decimal Encours { get; set; }

    /// <summary>Actif, Gele ou SansAcces.</summary>
    public string Acces { get; set; } = string.Empty;
    public string? DerniereOperation { get; set; }
}

public sealed class ResumePortefeuilleXml
{
    public int Clients { get; set; }
    public int NouveauxClientsMois { get; set; }
    public decimal Encours { get; set; }
    public decimal VariationEncoursMensuellePourcent { get; set; }
    public int ComptesOuvertsMois { get; set; }
    public int ComptesEpargneOuvertsMois { get; set; }
    public int AccesEnLigneActifs { get; set; }
    public int DemandesAccesEnAttente { get; set; }
}

[XmlRoot("PortefeuilleClients")]
public sealed class PortefeuilleClientsXml
{
    public ResumePortefeuilleXml Resume { get; set; } = new();

    [XmlArray("Clients"), XmlArrayItem("Client")]
    public List<ClientResumeXml> Clients { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }
}

public sealed class CompteClientXml
{
    public Guid Id { get; set; }
    public string Numero { get; set; } = string.Empty;
    public string? Intitule { get; set; }
    public string Type { get; set; } = string.Empty;
    public decimal Solde { get; set; }

    /// <summary>Actif, Bloque ou Cloture.</summary>
    public string Statut { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd.</summary>
    public string? OuvertLe { get; set; }
    public string? DepotInitialAttendu { get; set; }
}

public sealed class OperationClientXml
{
    public string Libelle { get; set; } = string.Empty;
    public string? Date { get; set; }
    public string Compte { get; set; } = string.Empty;
    public decimal Montant { get; set; }

    /// <summary>Credit ou Debit.</summary>
    public string Sens { get; set; } = string.Empty;
}

public sealed class AccesEnLigneClientXml
{
    public string Etat { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd ; absent sans accès.</summary>
    public string? ActiveLe { get; set; }
    public string? DerniereConnexion { get; set; }
    public bool DoubleAuthentification { get; set; }
}

public sealed class CoordonneesClientXml
{
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    public string? Adresse { get; set; }
    public string? DateNaissance { get; set; }
}

public sealed class EvenementFicheXml
{
    public string? Quand { get; set; }
    public string? Auteur { get; set; }
    public string? Action { get; set; }
    public bool Sensible { get; set; }
}

[XmlRoot("FicheClient")]
public sealed class FicheClientXml
{
    public ClientResumeXml Client { get; set; } = new();
    public string? ClientDepuis { get; set; }
    public string? IdentiteVerifieeLe { get; set; }
    public string? Rccm { get; set; }

    [XmlArray("Comptes"), XmlArrayItem("Compte")]
    public List<CompteClientXml> Comptes { get; set; } = [];

    [XmlArray("Operations"), XmlArrayItem("Operation")]
    public List<OperationClientXml> Operations { get; set; } = [];
    public AccesEnLigneClientXml Acces { get; set; } = new();
    public CoordonneesClientXml Coordonnees { get; set; } = new();
    public string? ConseillerReferent { get; set; }

    [XmlArray("Journal"), XmlArrayItem("Evenement")]
    public List<EvenementFicheXml> Journal { get; set; } = [];
}

public sealed class CompteResumeXml
{
    public Guid Id { get; set; }
    public string Numero { get; set; } = string.Empty;
    public string? Intitule { get; set; }
    public string Type { get; set; } = string.Empty;
    public decimal Solde { get; set; }
    public string Statut { get; set; } = string.Empty;
    public string? OuvertLe { get; set; }
    public Guid ClientId { get; set; }
    public string? Titulaire { get; set; }
    public string? NumeroClient { get; set; }
    public string? DerniereOperation { get; set; }
}

public sealed class ResumeComptesXml
{
    public int Comptes { get; set; }
    public decimal Encours { get; set; }
    public int Courants { get; set; }
    public int Epargnes { get; set; }
    public int Professionnels { get; set; }
    public int Bloques { get; set; }
}

[XmlRoot("PortefeuilleComptes")]
public sealed class PortefeuilleComptesXml
{
    public ResumeComptesXml Resume { get; set; } = new();

    [XmlArray("Comptes"), XmlArrayItem("Compte")]
    public List<CompteResumeXml> Comptes { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }
}

[XmlRoot("DetailCompte")]
public sealed class DetailCompteXml
{
    public CompteResumeXml Compte { get; set; } = new();
    public ClientResumeXml Titulaire { get; set; } = new();

    [XmlArray("Operations"), XmlArrayItem("Operation")]
    public List<OperationClientXml> Operations { get; set; } = [];
}

public sealed class DemandeAccesXml
{
    public Guid Id { get; set; }
    public ClientResumeXml Client { get; set; } = new();
    public string? Recue { get; set; }
    public string? Canal { get; set; }
    public bool IdentiteVerifiee { get; set; }
}

public sealed class AccesResumeXml
{
    public ClientResumeXml Client { get; set; } = new();
    public string? DerniereConnexion { get; set; }
    public bool DoubleAuthentification { get; set; }
}

[XmlRoot("PortefeuilleAcces")]
public sealed class PortefeuilleAccesXml
{
    public int Actifs { get; set; }
    public int Geles { get; set; }

    [XmlArray("Demandes"), XmlArrayItem("Demande")]
    public List<DemandeAccesXml> Demandes { get; set; } = [];

    [XmlArray("Acces"), XmlArrayItem("Acces")]
    public List<AccesResumeXml> Acces { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }
}

[XmlRoot("NombreDemandes")]
public sealed class NombreDemandesXml
{
    public int Nombre { get; set; }
}

/// <summary>Réponse à la création d'un client (Client) et à l'ouverture d'un compte (Compte) : seuls les numéros servent.</summary>
[XmlRoot("Client")]
public sealed class ClientCreeXml
{
    public Guid Id { get; set; }
    public string NumeroClient { get; set; } = string.Empty;

    [XmlArray("Comptes"), XmlArrayItem("Compte")]
    public List<CompteCreeXml> Comptes { get; set; } = [];
}

[XmlRoot("Compte")]
public sealed class CompteCreeXml
{
    public string NumeroCompte { get; set; } = string.Empty;
}

[XmlRoot("CoordonneesModifiees")]
public sealed class CoordonneesModifieesXml
{
    public CoordonneesClientXml Coordonnees { get; set; } = new();
}

// ---------- Corps des requêtes ----------

[XmlRoot("DecisionAcces")]
public sealed class DecisionAccesRequete
{
    public string Motif { get; set; } = string.Empty;
}

[XmlRoot("NouveauClient")]
public sealed class NouveauClientRequete
{
    public string Nom { get; set; } = string.Empty;

    public string? Civilite { get; set; }

    /// <summary>Absent pour un professionnel.</summary>
    public string? Prenom { get; set; }
    public string? Email { get; set; }
    public string? Telephone { get; set; }
    public string? Adresse { get; set; }

    /// <summary>yyyy-MM-dd.</summary>
    public string? DateNaissance { get; set; }
    public string? Rccm { get; set; }

    // Pas de ConseillerId : l'API range le client dans le portefeuille du conseiller qui le crée ; créé par un administrateur,
    // il reste sans conseiller attitré (l'API refuserait l'identifiant de l'administrateur, qui n'est pas un conseiller).
    public string Type { get; set; } = string.Empty;
    public string? TypePiece { get; set; }
    public string? NumeroPiece { get; set; }
    public string TypeComptePrincipal { get; set; } = string.Empty;
    public string Devise { get; set; } = string.Empty;

    /// <summary>Demande d'ouverture du site acceptée par cette création.</summary>
    public string? DemandeId { get; set; }
}

[XmlRoot("OuvertureCompte")]
public sealed class OuvertureCompteRequete
{
    public Guid ClientId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Devise { get; set; } = string.Empty;
    public string Intitule { get; set; } = string.Empty;
    public decimal DepotInitial { get; set; }
    public string Origine { get; set; } = string.Empty;
    public string? CompteSource { get; set; }
    public string? Justificatif { get; set; }
    public string Motif { get; set; } = string.Empty;
}

[XmlRoot("NouvelleTransaction")]
public sealed class NouvelleTransactionRequete
{
    public string Type { get; set; } = string.Empty;
    public decimal Montant { get; set; }
    public string Libelle { get; set; } = string.Empty;
    public Guid CompteSourceId { get; set; }
    public string NumeroCompteDestination { get; set; } = string.Empty;
    public string NomBeneficiaire { get; set; } = string.Empty;
    public Guid Cle { get; set; }
}

[XmlRoot("Transaction")]
public sealed class TransactionCreeXml
{
    public string Reference { get; set; } = string.Empty;
}

[XmlRoot("ModificationCoordonnees")]
public sealed class ModificationCoordonneesRequete
{
    public string Telephone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Adresse { get; set; }
    public string Motif { get; set; } = string.Empty;
}
