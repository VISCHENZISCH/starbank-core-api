using System.Xml.Serialization;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

// Copies des contrats XML de l'API Core (StarBank.Application.Controle).

[XmlRoot("ControleInterne")]
public sealed class ControleInterneXml
{
    public DateTime VerifieLe { get; set; }
    public int Comptes { get; set; }
    public int NombreSoldesFaux { get; set; }
    public ControleAutomatiqueXml? DernierControle { get; set; }

    [XmlArray("SoldesFaux"), XmlArrayItem("Solde")]
    public List<SoldeFauxXml> SoldesFaux { get; set; } = [];

    [XmlArray("Caisses"), XmlArrayItem("Caisse")]
    public List<CaisseControleeXml> Caisses { get; set; } = [];
}

public sealed class ControleAutomatiqueXml
{
    public DateTime FaitLe { get; set; }
    public int Comptes { get; set; }
    public int SoldesFaux { get; set; }
}

public sealed class SoldeFauxXml
{
    public string NumeroCompte { get; set; } = string.Empty;
    public string Client { get; set; } = string.Empty;
    public decimal Solde { get; set; }
    public decimal SoldeCalcule { get; set; }
}

public sealed class CaisseControleeXml
{
    public Guid Id { get; set; }

    /// <summary>« 2026-12-24 ».</summary>
    public string Jour { get; set; } = string.Empty;
    public string Guichetier { get; set; } = string.Empty;

    /// <summary>AExpliquer, NonCloturee ou Expliquee.</summary>
    public string Etat { get; set; } = string.Empty;
    public decimal? EspecesAttendues { get; set; }
    public decimal? EspecesComptees { get; set; }
    public string? ClotureePar { get; set; }
    public string? Motif { get; set; }
    public string? ExpliquePar { get; set; }
    public DateTime? ExpliqueLe { get; set; }
}

[XmlRoot("PointsAControler")]
public sealed class PointsAControlerXml
{
    public int SoldesFaux { get; set; }
    public int Caisses { get; set; }
}

[XmlRoot("ClotureAbsent")]
public sealed class ClotureAbsentRequete
{
    public decimal EspecesComptees { get; set; }
    public string Motif { get; set; } = string.Empty;
}

[XmlRoot("ExplicationEcart")]
public sealed class ExplicationEcartRequete
{
    public string Motif { get; set; } = string.Empty;
}
