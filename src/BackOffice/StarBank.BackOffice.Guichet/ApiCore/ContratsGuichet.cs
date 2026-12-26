using System.Xml.Serialization;

namespace StarBank.BackOffice.Guichet.ApiCore;

// Copies des contrats XML de l'API Core (route api/guichet). Le back-office ne référence aucun projet de l'API :
// seul le format XML est partagé. Les valeurs facultatives sont lues en texte (absentes ou vides = nulles).

public sealed class OperationCaisseXml
{
    public string Reference { get; set; } = string.Empty;
    public string NumeroCompte { get; set; } = string.Empty;
    public string Titulaire { get; set; } = string.Empty;

    /// <summary>Depot ou Retrait.</summary>
    public string Sens { get; set; } = string.Empty;
    public decimal Montant { get; set; }

    /// <summary>Executee, EnAttente, Validee ou Rejetee.</summary>
    public string Statut { get; set; } = string.Empty;
    public DateTime SaisieLe { get; set; }

    /// <summary>Date de la décision de la comptabilité ; absente tant que l'opération n'est pas décidée.</summary>
    public string? DecideLe { get; set; }
    public string? Motif { get; set; }
    public string? MotifRejet { get; set; }
}

[XmlRoot("Caisse")]
public sealed class CaisseXml
{
    /// <summary>yyyy-MM-dd.</summary>
    public string Jour { get; set; } = string.Empty;

    /// <summary>NonOuverte, Ouverte ou Cloturee.</summary>
    public string Statut { get; set; } = string.Empty;
    public decimal FondsOuverture { get; set; }
    public string? OuverteLe { get; set; }
    public string? ClotureeLe { get; set; }
    public string? EspecesComptees { get; set; }

    /// <summary>Espèces attendues, figées par l'API à la clôture ; absentes tant que la caisse n'est pas clôturée.</summary>
    public string? EspecesAttenduesCloture { get; set; }

    /// <summary>Espèces attendues à cet instant ; absentes si la caisse n'est pas ouverte.</summary>
    public string? EspecesAttendues { get; set; }

    /// <summary>yyyy-MM-dd ; absent quand aucune caisse d'un jour passé n'est restée ouverte.</summary>
    public string? AncienneOuverte { get; set; }

    [XmlArray("Operations"), XmlArrayItem("Operation")]
    public List<OperationCaisseXml> Operations { get; set; } = [];

    [XmlArray("Reglements"), XmlArrayItem("Operation")]
    public List<OperationCaisseXml> Reglements { get; set; } = [];
}

[XmlRoot("OuvertureCaisse")]
public sealed class OuvertureCaisseRequete
{
    public decimal FondsOuverture { get; set; }
}

[XmlRoot("ClotureCaisse")]
public sealed class ClotureCaisseRequete
{
    public decimal EspecesComptees { get; set; }

    /// <summary>Clôture tardive seulement.</summary>
    public string? Jour { get; set; }
    public string? Motif { get; set; }
}

[XmlRoot("Compte")]
public sealed class CompteGuichetXml
{
    public string NumeroCompte { get; set; } = string.Empty;
    public string Titulaire { get; set; } = string.Empty;

    /// <summary>Courant, Epargne ou Professionnel.</summary>
    public string Type { get; set; } = string.Empty;
    public decimal Solde { get; set; }
    public bool Bloque { get; set; }

    /// <summary>Absents tous les deux quand le titulaire n'a pas de pièce enregistrée.</summary>
    public string? TypePiece { get; set; }
    public string? PieceFin { get; set; }

    /// <summary>Dépôt initial en espèces attendu au guichet ; absent quand rien n'est attendu.</summary>
    public string? DepotInitialAttendu { get; set; }
}

[XmlRoot("ComptesGuichet")]
public sealed class ComptesGuichetXml
{
    [XmlElement("Compte")]
    public List<CompteGuichetXml> Elements { get; set; } = [];
}

public sealed class PieceRequete
{
    public string Type { get; set; } = string.Empty;
    public string Numero { get; set; } = string.Empty;
}

[XmlRoot("OperationGuichet")]
public sealed class OperationGuichetRequete
{
    public Guid Cle { get; set; }
    public string NumeroCompte { get; set; } = string.Empty;
    public string Sens { get; set; } = string.Empty;
    public decimal Montant { get; set; }
    public string? Motif { get; set; }

    /// <summary>Retrait seulement.</summary>
    public PieceRequete? Piece { get; set; }
}

[XmlRoot("ResultatOperation")]
public sealed class ResultatOperationXml
{
    public string Reference { get; set; } = string.Empty;

    /// <summary>Executee ou EnAttente.</summary>
    public string Statut { get; set; } = string.Empty;
    public decimal NouveauSolde { get; set; }
}
