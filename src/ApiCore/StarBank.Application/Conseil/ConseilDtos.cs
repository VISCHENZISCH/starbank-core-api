using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Domain.Enums;

namespace StarBank.Application.Conseil;

// ---------- Lecture : portefeuille, fiche, comptes, accès en ligne ----------

/// <summary>État de l'accès en ligne d'un client (SansAcces : aucun accès activé).</summary>
public enum EtatAccesClient
{
    Actif,
    Gele,
    SansAcces
}

public enum FiltreClients
{
    Tous,
    Particuliers,
    Professionnels,
    AccesActif,
    AccesGele,
    SansAcces
}

/// <summary>Statut d'un compte vu du Conseil. Cloture n'existe pas côté API (aucune clôture) : le filtre ne ramène rien.</summary>
public enum StatutCompteConseil
{
    Actif,
    Bloque,
    Cloture
}

public enum FiltreAcces
{
    Actifs,
    Geles
}

public enum SensMouvement
{
    Credit,
    Debit
}

[XmlType("ClientResume")]
public class ClientResumeDto
{
    public Guid Id { get; set; }

    /// <summary>Vide pour un professionnel (le nom porte alors la raison sociale).</summary>
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public TypeClient Type { get; set; }
    public string NumeroClient { get; set; } = string.Empty;
    public int NombreComptes { get; set; }
    public decimal Encours { get; set; }
    public EtatAccesClient Acces { get; set; }

    /// <summary>Dernière opération exécutée ou validée sur un compte du client ; absente sans opération.</summary>
    public DateTime? DerniereOperation { get; set; }

    public bool ShouldSerializeDerniereOperation() => DerniereOperation.HasValue;
}

[XmlType("ResumePortefeuille")]
public class ResumePortefeuilleDto
{
    public int Clients { get; set; }
    public int NouveauxClientsMois { get; set; }
    public decimal Encours { get; set; }

    /// <summary>Variation de l'encours depuis le début du mois (jour de l'agence), en %, recalculée depuis les mouvements exécutés ou validés.</summary>
    public decimal VariationEncoursMensuellePourcent { get; set; }
    public int ComptesOuvertsMois { get; set; }
    public int ComptesEpargneOuvertsMois { get; set; }
    public int AccesEnLigneActifs { get; set; }
    public int DemandesAccesEnAttente { get; set; }
}

[XmlRoot("PortefeuilleClients")]
public class PortefeuilleClientsDto
{
    public ResumePortefeuilleDto Resume { get; set; } = new();

    [XmlArray("Clients"), XmlArrayItem("Client")]
    public List<ClientResumeDto> Clients { get; set; } = new();

    /// <summary>Clients correspondant au filtre et à la recherche.</summary>
    public int Total { get; set; }

    /// <summary>Page effectivement renvoyée (la dernière si la page demandée est trop grande).</summary>
    public int Page { get; set; }
    public int Taille { get; set; }
}

[XmlType("CompteClient")]
public class CompteClientDto
{
    /// <summary>Identifiant du compte : sert aux routes api/comptes/{id}/bloquer et /debloquer.</summary>
    public Guid Id { get; set; }

    public string Numero { get; set; } = string.Empty;
    public string Intitule { get; set; } = string.Empty;
    public TypeCompte Type { get; set; }
    public decimal Solde { get; set; }
    public StatutCompteConseil Statut { get; set; }

    /// <summary>Jour d'ouverture (yyyy-MM-dd, jour de l'agence).</summary>
    public string OuvertLe { get; set; } = string.Empty;

    /// <summary>Dépôt initial en espèces attendu au guichet ; absent quand rien n'est attendu.</summary>
    public decimal? DepotInitialAttendu { get; set; }

    public bool ShouldSerializeDepotInitialAttendu() => DepotInitialAttendu.HasValue;
}

[XmlType("OperationClient")]
public class OperationClientDto
{
    public string Libelle { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public string Compte { get; set; } = string.Empty;
    public decimal Montant { get; set; }
    public SensMouvement Sens { get; set; }
}

[XmlType("AccesEnLigneClient")]
public class AccesEnLigneClientDto
{
    public EtatAccesClient Etat { get; set; }

    /// <summary>Jour d'activation (yyyy-MM-dd) ; absent sans accès.</summary>
    public string? ActiveLe { get; set; }
    public DateTime? DerniereConnexion { get; set; }
    public bool DoubleAuthentification { get; set; }

    public bool ShouldSerializeActiveLe() => ActiveLe is not null;
    public bool ShouldSerializeDerniereConnexion() => DerniereConnexion.HasValue;
}

/// <summary>Coordonnées en clair : le back-office les masque à l'affichage.</summary>
[XmlType("CoordonneesClient")]
public class CoordonneesClientDto
{
    public string Telephone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Adresse { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd ; absente pour un professionnel.</summary>
    public string? DateNaissance { get; set; }

    public bool ShouldSerializeDateNaissance() => DateNaissance is not null;
}

[XmlType("EvenementFiche")]
public class EvenementFicheDto
{
    public DateTime Quand { get; set; }

    /// <summary>Identifiant de connexion de l'employé ; « inconnu » si l'employé n'est pas identifié.</summary>
    public string Auteur { get; set; } = string.Empty;

    /// <summary>Libellé de l'action ; une modification de coordonnées nomme les champs changés, jamais les valeurs.</summary>
    public string Action { get; set; } = string.Empty;
    public bool Sensible { get; set; }
}

[XmlRoot("FicheClient")]
public class FicheClientDto
{
    public ClientResumeDto Client { get; set; } = new();

    /// <summary>Jour de création (yyyy-MM-dd, jour de l'agence).</summary>
    public string ClientDepuis { get; set; } = string.Empty;

    /// <summary>Jour où la pièce d'identité a été enregistrée (yyyy-MM-dd) ; absent sans pièce.</summary>
    public string? IdentiteVerifieeLe { get; set; }

    /// <summary>RCCM d'un client professionnel ; absent pour un particulier.</summary>
    public string? Rccm { get; set; }

    [XmlArray("Comptes"), XmlArrayItem("Compte")]
    public List<CompteClientDto> Comptes { get; set; } = new();

    /// <summary>Les 10 plus récentes d'abord (opérations exécutées ou validées).</summary>
    [XmlArray("Operations"), XmlArrayItem("Operation")]
    public List<OperationClientDto> Operations { get; set; } = new();

    public AccesEnLigneClientDto Acces { get; set; } = new();
    public CoordonneesClientDto Coordonnees { get; set; } = new();

    /// <summary>Nom du conseiller du client ; vide sans conseiller.</summary>
    public string ConseillerReferent { get; set; } = string.Empty;

    /// <summary>Les 50 plus récents d'abord.</summary>
    [XmlArray("Journal"), XmlArrayItem("Evenement")]
    public List<EvenementFicheDto> Journal { get; set; } = new();

    public bool ShouldSerializeIdentiteVerifieeLe() => IdentiteVerifieeLe is not null;
    public bool ShouldSerializeRccm() => Rccm is not null;
}

[XmlType("CompteResume")]
public class CompteResumeDto
{
    /// <summary>Identifiant du compte : sert aux routes api/comptes/{id}/bloquer et /debloquer.</summary>
    public Guid Id { get; set; }

    public string Numero { get; set; } = string.Empty;
    public string Intitule { get; set; } = string.Empty;
    public TypeCompte Type { get; set; }
    public decimal Solde { get; set; }
    public StatutCompteConseil Statut { get; set; }
    public string OuvertLe { get; set; } = string.Empty;
    public Guid ClientId { get; set; }
    public string Titulaire { get; set; } = string.Empty;
    public string NumeroClient { get; set; } = string.Empty;
    public DateTime? DerniereOperation { get; set; }

    public bool ShouldSerializeDerniereOperation() => DerniereOperation.HasValue;
}

[XmlType("ResumeComptes")]
public class ResumeComptesDto
{
    public int Comptes { get; set; }
    public decimal Encours { get; set; }
    public int Courants { get; set; }
    public int Epargnes { get; set; }
    public int Professionnels { get; set; }
    public int Bloques { get; set; }
}

[XmlRoot("PortefeuilleComptes")]
public class PortefeuilleComptesDto
{
    public ResumeComptesDto Resume { get; set; } = new();

    [XmlArray("Comptes"), XmlArrayItem("Compte")]
    public List<CompteResumeDto> Comptes { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }
}

[XmlRoot("DetailCompte")]
public class DetailCompteDto
{
    public CompteResumeDto Compte { get; set; } = new();
    public ClientResumeDto Titulaire { get; set; } = new();

    /// <summary>Les 20 plus récentes d'abord (opérations exécutées ou validées).</summary>
    [XmlArray("Operations"), XmlArrayItem("Operation")]
    public List<OperationClientDto> Operations { get; set; } = new();
}

[XmlType("DemandeAcces")]
public class DemandeAccesDto
{
    public Guid Id { get; set; }
    public ClientResumeDto Client { get; set; } = new();
    public DateTime Recue { get; set; }

    /// <summary>« Application StarBank » ou « Agence ».</summary>
    public string Canal { get; set; } = string.Empty;
    public bool IdentiteVerifiee { get; set; }
}

[XmlType("AccesResume")]
public class AccesResumeDto
{
    public ClientResumeDto Client { get; set; } = new();
    public DateTime? DerniereConnexion { get; set; }
    public bool DoubleAuthentification { get; set; }

    public bool ShouldSerializeDerniereConnexion() => DerniereConnexion.HasValue;
}

[XmlRoot("PortefeuilleAcces")]
public class PortefeuilleAccesDto
{
    /// <summary>Accès actifs et gelés du portefeuille entier (indépendants du filtre).</summary>
    public int Actifs { get; set; }
    public int Geles { get; set; }

    /// <summary>Demandes en attente du portefeuille (200 au plus), les plus anciennes d'abord.</summary>
    [XmlArray("Demandes"), XmlArrayItem("Demande")]
    public List<DemandeAccesDto> Demandes { get; set; } = new();

    [XmlArray("Acces"), XmlArrayItem("Acces")]
    public List<AccesResumeDto> Acces { get; set; } = new();

    /// <summary>Accès correspondant au filtre et à la recherche.</summary>
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }
}

[XmlRoot("NombreDemandes")]
public class NombreDemandesDto
{
    public int Nombre { get; set; }
}

// ---------- Actions sur l'accès en ligne ----------

/// <summary>Gel, réactivation, activation ou refus : le motif (20 à 500 caractères) est obligatoire et inscrit au journal d'audit.</summary>
[XmlRoot("DecisionAcces")]
public class DecisionAccesRequest : IValidatableObject
{
    [Required(AllowEmptyStrings = false)] public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        ValiderMotif(Motif).Select(e => new ValidationResult(e.Message, [e.Champ]));

    public const int MotifMin = 20;
    public const int MotifMax = 500;

    public static IReadOnlyList<(string Champ, string Message)> ValiderMotif(string? motif, string champ = nameof(Motif))
    {
        var m = string.IsNullOrWhiteSpace(motif) ? null : motif.Trim();
        return m is null || m.Length < MotifMin || m.Length > MotifMax
            ? [(champ, $"Le motif doit faire entre {MotifMin} et {MotifMax} caractères.")]
            : [];
    }
}

[XmlRoot("NouveauCodeEnvoye")]
public class NouveauCodeEnvoyeDto
{
    public DateTime EnvoyeLe { get; set; }

    /// <summary>Adresse e-mail masquée (« e****@test.bj ») ; le code n'est jamais renvoyé.</summary>
    public string Courriel { get; set; } = string.Empty;
}

[XmlRoot("DemandeAccesCreee")]
public class DemandeAccesCreeeDto
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public DateTime Recue { get; set; }
    public string Canal { get; set; } = string.Empty;
    public bool IdentiteVerifiee { get; set; }
    public StatutDemandeAcces Statut { get; set; }
}

[XmlRoot("DemandeTraitee")]
public class DemandeTraiteeDto
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public StatutDemandeAcces Statut { get; set; }
    public DateTime TraiteeLe { get; set; }
}

// ---------- Coordonnées ----------

[XmlRoot("ModificationCoordonnees")]
public class ModifierCoordonneesRequest : IValidatableObject
{
    [Required(AllowEmptyStrings = false), Phone, StringLength(20)] public string Telephone { get; set; } = string.Empty;
    [EmailAddress, StringLength(255)] public string? Email { get; set; }
    [StringLength(200)] public string? Adresse { get; set; }
    [Required(AllowEmptyStrings = false)] public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        DecisionAccesRequest.ValiderMotif(Motif).Select(e => new ValidationResult(e.Message, [e.Champ]));
}

[XmlRoot("CoordonneesModifiees")]
public class CoordonneesModifieesDto
{
    public CoordonneesClientDto Coordonnees { get; set; } = new();

    /// <summary>Noms des champs changés (téléphone, e-mail, adresse), jamais leurs valeurs.</summary>
    [XmlArray("ChampsChanges"), XmlArrayItem("Champ")]
    public List<string> ChampsChanges { get; set; } = new();
}
