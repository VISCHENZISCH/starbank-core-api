using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Domain.Enums;

namespace StarBank.Application.Guichet;

public enum StatutCaisse
{
    NonOuverte,
    Ouverte,
    Cloturee
}

[XmlRoot("Caisse"), XmlType("Caisse")]
public class CaisseDto
{
    /// <summary>Jour de l'agence au format yyyy-MM-dd.</summary>
    public string Jour { get; set; } = string.Empty;
    public StatutCaisse Statut { get; set; }
    public decimal FondsOuverture { get; set; }
    public DateTime? OuverteLe { get; set; }
    public DateTime? ClotureeLe { get; set; }
    public decimal? EspecesComptees { get; set; }

    /// <summary>Espèces attendues, figées à la clôture ; absent tant que la caisse n'est pas clôturée.</summary>
    public decimal? EspecesAttenduesCloture { get; set; }

    /// <summary>Espèces attendues à cet instant ; absent si la caisse n'est pas ouverte.</summary>
    public decimal? EspecesAttendues { get; set; }

    /// <summary>Plus ancien jour passé (yyyy-MM-dd) dont la caisse est restée ouverte : à clôturer avant d'ouvrir celle du jour. Absent sinon.</summary>
    public string? AncienneOuverte { get; set; }

    // Éléments absents (et non xsi:nil) quand ils sont nuls.
    public bool ShouldSerializeOuverteLe() => OuverteLe.HasValue;
    public bool ShouldSerializeClotureeLe() => ClotureeLe.HasValue;
    public bool ShouldSerializeEspecesComptees() => EspecesComptees.HasValue;
    public bool ShouldSerializeEspecesAttendues() => EspecesAttendues.HasValue;
    public bool ShouldSerializeEspecesAttenduesCloture() => EspecesAttenduesCloture.HasValue;

    [XmlArray("Operations"), XmlArrayItem("Operation")]
    public List<OperationCaisseDto> Operations { get; set; } = new();

    /// <summary>Opérations des jours précédents réglées dans cette caisse ouverte : retraits validés à payer, dépôts rejetés à rendre.</summary>
    [XmlArray("Reglements"), XmlArrayItem("Operation")]
    public List<OperationCaisseDto> Reglements { get; set; } = new();
}

[XmlType("OperationCaisse")]
public class OperationCaisseDto
{
    public string Reference { get; set; } = string.Empty;
    public string NumeroCompte { get; set; } = string.Empty;
    public string Titulaire { get; set; } = string.Empty;
    public TypeTransaction Sens { get; set; }
    public decimal Montant { get; set; }
    public StatutTransaction Statut { get; set; }
    public DateTime SaisieLe { get; set; }

    /// <summary>Date de la validation ou du rejet par la comptabilité ; absente si pas encore décidée.</summary>
    public DateTime? DecideLe { get; set; }
    public string? Motif { get; set; }
    public string? MotifRejet { get; set; }

    public bool ShouldSerializeDecideLe() => DecideLe.HasValue;
}

[XmlRoot("OuvertureCaisse")]
public class OuvertureCaisseRequest
{
    public decimal FondsOuverture { get; set; }
}

[XmlRoot("ClotureCaisse")]
public class ClotureCaisseRequest
{
    [Range(typeof(decimal), "0", "999999999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "Les espèces comptées doivent être positives ou nulles.")]
    public decimal EspecesComptees { get; set; }

    /// <summary>Jour de la caisse (yyyy-MM-dd) ; absent : aujourd'hui. Un jour passé est une clôture tardive.</summary>
    public string? Jour { get; set; }

    /// <summary>Obligatoire pour une clôture tardive (20 à 500 caractères) ; noté dans l'audit.</summary>
    public string? Motif { get; set; }
}

[XmlRoot("Compte"), XmlType("CompteGuichet")]
public class CompteGuichetDto
{
    public string NumeroCompte { get; set; } = string.Empty;
    public string Titulaire { get; set; } = string.Empty;
    public TypeCompte Type { get; set; }
    public decimal Solde { get; set; }
    public bool Bloque { get; set; }
    public TypePiece? TypePiece { get; set; }
    public string? PieceFin { get; set; }

    /// <summary>Dépôt initial en espèces attendu à l'ouverture du compte ; un dépôt exécuté l'efface. Absent quand rien n'est attendu.</summary>
    public decimal? DepotInitialAttendu { get; set; }

    public bool ShouldSerializeTypePiece() => TypePiece.HasValue;
    public bool ShouldSerializeDepotInitialAttendu() => DepotInitialAttendu.HasValue;
}

[XmlRoot("ComptesGuichet")]
public class ComptesGuichetDto
{
    [XmlElement("Compte")]
    public List<CompteGuichetDto> Elements { get; set; } = new();
}

[XmlType("PiecePresentee")]
public class PiecePresenteeRequest
{
    /// <summary>Nullable : un type absent est refusé (400) au lieu de valoir CarteIdentite par défaut.</summary>
    public TypePiece? Type { get; set; }
    public string Numero { get; set; } = string.Empty;
}

[XmlRoot("OperationGuichet")]
public class OperationGuichetRequest
{
    /// <summary>Clé d'idempotence : un second envoi avec la même clé renvoie le résultat du premier.</summary>
    public Guid Cle { get; set; }

    [Required(AllowEmptyStrings = false)] public string NumeroCompte { get; set; } = string.Empty;
    /// <summary>Nullable : un sens absent est refusé (400).</summary>
    public TypeTransaction? Sens { get; set; }
    public decimal Montant { get; set; }
    public string? Motif { get; set; }

    /// <summary>Retrait seulement ; ignorée pour un dépôt.</summary>
    public PiecePresenteeRequest? Piece { get; set; }
}

[XmlRoot("ResultatOperation")]
public class ResultatOperationDto
{
    public string Reference { get; set; } = string.Empty;
    public StatutTransaction Statut { get; set; }

    /// <summary>Solde du compte après l'opération ; inchangé pour une opération en attente.</summary>
    public decimal NouveauSolde { get; set; }
}
