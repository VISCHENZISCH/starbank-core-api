using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Application.Common;

namespace StarBank.Application.Controle;

/// <summary>Contrôle interne : soldes recalculés à l'instant, écarts de caisse et caisses jamais clôturées.</summary>
[XmlRoot("ControleInterne")]
public class ControleInterneDto
{
    public DateTime VerifieLe { get; set; }

    /// <summary>Nombre de comptes vérifiés.</summary>
    public int Comptes { get; set; }

    /// <summary>Nombre total de soldes faux ; la liste s'arrête à <see cref="ControleService.SoldesMax"/>.</summary>
    public int NombreSoldesFaux { get; set; }

    /// <summary>Absent tant qu'aucun contrôle automatique n'a eu lieu.</summary>
    public ControleAutomatiqueDto? DernierControle { get; set; }

    [XmlArray("SoldesFaux"), XmlArrayItem("Solde")]
    public List<SoldeFauxDto> SoldesFaux { get; set; } = [];

    /// <summary>Écarts à expliquer et caisses non clôturées, puis écarts expliqués depuis 31 jours au plus.</summary>
    [XmlArray("Caisses"), XmlArrayItem("Caisse")]
    public List<CaisseControleeDto> Caisses { get; set; } = [];
}

public class ControleAutomatiqueDto
{
    public DateTime FaitLe { get; set; }
    public int Comptes { get; set; }
    public int SoldesFaux { get; set; }
}

public class SoldeFauxDto
{
    public string NumeroCompte { get; set; } = string.Empty;
    public string Client { get; set; } = string.Empty;

    /// <summary>Solde enregistré sur le compte.</summary>
    public decimal Solde { get; set; }

    /// <summary>Solde obtenu en additionnant les opérations exécutées ou validées.</summary>
    public decimal SoldeCalcule { get; set; }
}

public enum EtatCaisseControlee
{
    AExpliquer,
    NonCloturee,
    Expliquee
}

public class CaisseControleeDto
{
    public Guid Id { get; set; }

    /// <summary>Jour de l'agence, « 2026-12-24 ».</summary>
    public string Jour { get; set; } = string.Empty;

    public string Guichetier { get; set; } = string.Empty;
    public EtatCaisseControlee Etat { get; set; }

    /// <summary>Absentes si la caisse n'est pas clôturée.</summary>
    public decimal? EspecesAttendues { get; set; }
    public decimal? EspecesComptees { get; set; }

    /// <summary>Comptable qui a clôturé à la place du guichetier absent ; absent si le guichetier l'a fait.</summary>
    public string? ClotureePar { get; set; }

    public string? Motif { get; set; }
    public string? ExpliquePar { get; set; }
    public DateTime? ExpliqueLe { get; set; }

    public bool ShouldSerializeEspecesAttendues() => EspecesAttendues.HasValue;
    public bool ShouldSerializeEspecesComptees() => EspecesComptees.HasValue;
    public bool ShouldSerializeExpliqueLe() => ExpliqueLe.HasValue;
}

/// <summary>Points à contrôler, pour la pastille du menu : lecture légère, sans recalcul des soldes.</summary>
[XmlRoot("PointsAControler")]
public class PointsAControlerDto
{
    /// <summary>Soldes faux du dernier contrôle automatique.</summary>
    public int SoldesFaux { get; set; }

    /// <summary>Écarts de caisse sans explication et caisses non clôturées.</summary>
    public int Caisses { get; set; }
}

/// <summary>Clôture, par un comptable, de la caisse d'un guichetier absent.</summary>
[XmlRoot("ClotureAbsent")]
public class CloturerPourAbsentRequest : IValidatableObject
{
    /// <summary>Nullable : un montant oublié est refusé (400) au lieu de valoir zéro.</summary>
    [Required(ErrorMessage = "Les espèces comptées sont obligatoires.")]
    [Range(typeof(decimal), "0", "999999999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "Les espèces comptées doivent être positives ou nulles.")]
    public decimal? EspecesComptees { get; set; }

    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte)
    {
        if (EspecesComptees is { } e && decimal.Round(e, 2) != e)
            yield return new ValidationResult("Le montant ne peut pas avoir plus de deux décimales.", [nameof(EspecesComptees)]);
        foreach (var erreur in Common.Motif.Verifier(Motif)) yield return erreur;
    }
}

[XmlRoot("ExplicationEcart")]
public class ExpliquerEcartRequest : IValidatableObject
{
    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => Common.Motif.Verifier(Motif);
}
