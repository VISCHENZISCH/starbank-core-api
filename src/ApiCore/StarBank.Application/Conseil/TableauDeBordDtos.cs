using System.Xml.Serialization;

namespace StarBank.Application.Conseil;

/// <summary>Période des chiffres clés (nouveaux clients, comptes ouverts, variation de l'encours), selon le calendrier de l'agence.</summary>
public enum PeriodeTableau
{
    Mois,
    Trimestre,
    Annee
}

/// <summary>Échelle de la série d'encours : fin de chacun des 12 derniers mois, ou de chacune des 5 dernières années.</summary>
public enum EchelleEncours
{
    Mensuel,
    Annuel
}

/// <summary>
/// Types de tâches. L'API ne produit que DemandesAccesEnLigne et DepotAConfirmer : elle ne connaît ni la date d'expiration
/// d'une pièce (PieceExpiree) ni les rendez-vous (RendezVous). Les deux valeurs restent dans l'énumération pour le contrat du back-office.
/// </summary>
public enum TypeTache
{
    DemandesAccesEnLigne,
    DepotAConfirmer,
    PieceExpiree,
    RendezVous
}

public enum SensActivite
{
    Credit,
    Debit,
    Neutre
}

public enum StatutActivite
{
    Validee,
    EnAttente,
    Rejetee
}

[XmlType("PointEncours")]
public class PointEncoursDto
{
    /// <summary>yyyy-MM-dd : dernier jour du mois ou de l'année, ou aujourd'hui (jour de l'agence) pour le point en cours.</summary>
    public string Date { get; set; } = string.Empty;
    public decimal Encours { get; set; }

    /// <summary>Vrai pour le dernier point (aujourd'hui).</summary>
    public bool EnCours { get; set; }
}

[XmlType("TacheConseiller")]
public class TacheDto
{
    public TypeTache Type { get; set; }
    public string Titre { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;

    /// <summary>Client concerné ; absent pour une tâche qui porte sur plusieurs clients.</summary>
    public Guid? ClientId { get; set; }

    public bool ShouldSerializeClientId() => ClientId.HasValue;
}

[XmlType("ActiviteRecente")]
public class ActiviteDto
{
    public string Client { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string NumeroCompte { get; set; } = string.Empty;
    public decimal Montant { get; set; }
    public SensActivite Sens { get; set; }
    public StatutActivite Statut { get; set; }

    /// <summary>UTC : date de la décision si elle existe, sinon date de l'opération.</summary>
    public DateTime Date { get; set; }
}

[XmlRoot("TableauDeBord")]
public class TableauDeBordDto
{
    /// <summary>Instant du calcul (UTC).</summary>
    public DateTime AuDate { get; set; }
    public int Clients { get; set; }
    public decimal Encours { get; set; }

    /// <summary>Variation de l'encours sur la période en cours, en %, recalculée depuis les mouvements exécutés ou validés.</summary>
    public decimal VariationEncoursPourcent { get; set; }
    public int NouveauxClients { get; set; }
    public int NouveauxClientsPeriodePrecedente { get; set; }
    public int ComptesOuverts { get; set; }
    public int ComptesEpargneOuverts { get; set; }
    public int AccesEnLigneActifs { get; set; }

    [XmlArray("SerieEncours"), XmlArrayItem("Point")]
    public List<PointEncoursDto> SerieEncours { get; set; } = new();

    [XmlArray("Taches"), XmlArrayItem("Tache")]
    public List<TacheDto> Taches { get; set; } = new();

    [XmlArray("Activites"), XmlArrayItem("Activite")]
    public List<ActiviteDto> Activites { get; set; } = new();
}
