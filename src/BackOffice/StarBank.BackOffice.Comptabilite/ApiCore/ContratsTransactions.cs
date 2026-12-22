using System.Xml.Serialization;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

// Copies des contrats XML de l'API Core (StarBank.Application.Transactions).
// Le back-office ne référence aucun projet de l'API : seul le format XML est partagé.

public class TransactionEnAttenteXml
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = string.Empty;

    /// <summary>Numéro du compte source.</summary>
    public string NumeroCompte { get; set; } = string.Empty;

    /// <summary>« Prénom Nom » du titulaire du compte source.</summary>
    public string Client { get; set; } = string.Empty;

    /// <summary>Depot, Retrait ou Virement.</summary>
    public string Type { get; set; } = string.Empty;
    public decimal Montant { get; set; }

    /// <summary>Numéro du compte bénéficiaire d'un virement ; absent sinon.</summary>
    public string? NumeroCompteDestination { get; set; }

    /// <summary>Titulaire du compte bénéficiaire d'un virement ; absent sinon.</summary>
    public string? ClientDestination { get; set; }

    /// <summary>Libellé de l'opération (« Retrait d'espèces · cumul du jour au-delà du seuil »…).</summary>
    public string? Libelle { get; set; }

    /// <summary>Motif donné à la saisie ; absent sinon.</summary>
    public string? MotifSaisie { get; set; }

    public string SaisiePar { get; set; } = string.Empty;
    public DateTime SaisieLe { get; set; }
}

[XmlRoot("TransactionsEnAttente")]
public sealed class TransactionsEnAttenteXml
{
    [XmlElement("TransactionEnAttente")]
    public List<TransactionEnAttenteXml> Elements { get; set; } = [];
}

/// <summary>Décision prise : racine « DecisionTransaction » pour une seule, élément « Decision » dans une page.</summary>
[XmlRoot("DecisionTransaction")]
public sealed class DecisionXml : TransactionEnAttenteXml
{
    /// <summary>Validee ou Rejetee.</summary>
    public string Statut { get; set; } = string.Empty;
    public string DecidePar { get; set; } = string.Empty;
    public DateTime DecideLe { get; set; }
    public string? Motif { get; set; }
}

public sealed class ResumeXml
{
    public int Decisions { get; set; }
    public int Validees { get; set; }
    public int Rejetees { get; set; }
    public decimal MontantValide { get; set; }
}

[XmlRoot("PageDecisions")]
public sealed class PageDecisionsXml
{
    [XmlElement("Decision")]
    public List<DecisionXml> Elements { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }
    public ResumeXml Resume { get; set; } = new();
}

public sealed class OperationExecuteeXml
{
    public string Reference { get; set; } = string.Empty;
    public string NumeroCompte { get; set; } = string.Empty;
    public string Client { get; set; } = string.Empty;

    /// <summary>Depot ou Retrait.</summary>
    public string Type { get; set; } = string.Empty;
    public decimal Montant { get; set; }
    public string SaisiePar { get; set; } = string.Empty;
    public DateTime SaisieLe { get; set; }
}

public sealed class ResumeExecuteesXml
{
    public int Depots { get; set; }
    public decimal MontantDepots { get; set; }
    public int Retraits { get; set; }
    public decimal MontantRetraits { get; set; }
}

[XmlRoot("OperationsExecutees")]
public sealed class OperationsExecuteesXml
{
    public ResumeExecuteesXml Resume { get; set; } = new();

    [XmlArray("Elements"), XmlArrayItem("Operation")]
    public List<OperationExecuteeXml> Elements { get; set; } = [];
}

/// <summary>Corps de la validation (facultatif côté API).</summary>
[XmlRoot("Decision")]
public sealed class ValidationRequete
{
    public string? Motif { get; set; }
}

[XmlRoot("Rejet")]
public sealed class RejetRequete
{
    public string Motif { get; set; } = string.Empty;
}
