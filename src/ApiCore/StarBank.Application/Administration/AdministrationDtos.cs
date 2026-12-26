using System.Xml.Serialization;
using StarBank.Application.Comptes;
using StarBank.Application.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Application.Administration;

// ---------- 1. Statistiques ----------

[XmlRoot("Statistiques")]
public class StatistiquesDto
{
    public DateTime GenereLe { get; set; }
    public StatsEmployesDto Employes { get; set; } = new();
    public StatsClientsDto Clients { get; set; } = new();
    public StatsComptesDto Comptes { get; set; } = new();
    public StatsTransactionsDto Transactions { get; set; } = new();
    public StatsSecuriteDto Securite24h { get; set; } = new();

    /// <summary>Sessions d'employés ouvertes (ni fermées ni expirées).</summary>
    public int SessionsOuvertes { get; set; }
}

public class StatsEmployesDto
{
    public int Total { get; set; }
    public int Actifs { get; set; }
    public int MotDePasseProvisoire { get; set; }

    [XmlArray("ParRole"), XmlArrayItem("Role")]
    public List<StatRoleDto> ParRole { get; set; } = new();
}

public class StatRoleDto
{
    [XmlAttribute] public Role Nom { get; set; }
    [XmlAttribute] public int Total { get; set; }
    [XmlAttribute] public int Actifs { get; set; }
}

public class StatsClientsDto
{
    public int Total { get; set; }
    public int Actifs { get; set; }
}

public class StatsComptesDto
{
    public int Total { get; set; }
    public int Bloques { get; set; }

    [XmlArray("ParDevise"), XmlArrayItem("Devise")]
    public List<StatDeviseDto> ParDevise { get; set; } = new();
}

public class StatDeviseDto
{
    [XmlAttribute] public string Code { get; set; } = string.Empty;
    [XmlAttribute] public int Comptes { get; set; }
    [XmlAttribute] public decimal Encours { get; set; }
}

public class StatsTransactionsDto
{
    public int EnAttente { get; set; }
    public int Validees { get; set; }
    public int Rejetees { get; set; }
    /// <summary>Opérations du guichet exécutées sous le seuil, sans validation (mouvement de fonds immédiat).</summary>
    public int Executees { get; set; }
    /// <summary>Transactions saisies depuis minuit, jour de l'agence (UTC+1).</summary>
    public int SaisiesAujourdhui { get; set; }
}

public class StatsSecuriteDto
{
    public DateTime Depuis { get; set; }
    public int ConnexionsReussies { get; set; }
    public int ConnexionsEchouees { get; set; }
    /// <summary>401 hors connexion : jeton absent, invalide, expiré ou révoqué.</summary>
    public int JetonsRefuses { get; set; }
    public int AccesInterdits { get; set; }
    public int LimitesAtteintes { get; set; }
    public int ErreursServeur { get; set; }
}

// ---------- 2. Transactions ----------

[XmlRoot("Transactions")]
public class TransactionPageDto
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }

    [XmlElement("Transaction")]
    public List<TransactionDto> Elements { get; set; } = new();
}

public class FiltreTransactions
{
    public StatutTransaction? Statut { get; set; }
    public TypeTransaction? Type { get; set; }
    public Guid? EmployeId { get; set; }
    /// <summary>Compte source ou destination.</summary>
    public Guid? CompteId { get; set; }
    public DateTimeOffset? Depuis { get; set; }
    public DateTimeOffset? Jusqua { get; set; }
    public decimal? MontantMin { get; set; }
    public decimal? MontantMax { get; set; }
    public int Page { get; set; } = 1;
    public int Taille { get; set; } = 50;
}

// ---------- 3. Comptes ----------

[XmlRoot("Comptes")]
public class ComptePageDto
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int Taille { get; set; }

    [XmlElement("Compte")]
    public List<CompteDto> Elements { get; set; } = new();
}

public class FiltreComptes
{
    public bool? Bloque { get; set; }
    public TypeCompte? Type { get; set; }
    public string? Devise { get; set; }
    public Guid? ClientId { get; set; }
    public decimal? SoldeMin { get; set; }
    public decimal? SoldeMax { get; set; }
    public int Page { get; set; } = 1;
    public int Taille { get; set; } = 50;
}

// ---------- 4. Échecs de connexion ----------

[XmlRoot("EchecsConnexion")]
public class EchecsConnexionDto
{
    public DateTime Depuis { get; set; }
    public int TotalEchecs { get; set; }
    /// <summary>Tentatives bloquées par la limite de débit (429) : le login tenté n'est alors pas connu.</summary>
    public int TotalBloquees { get; set; }

    [XmlArray("ParLogin"), XmlArrayItem("EchecLogin")]
    public List<EchecLoginDto> ParLogin { get; set; } = new();

    [XmlArray("ParAdresseIp"), XmlArrayItem("EchecAdresseIp")]
    public List<EchecAdresseIpDto> ParAdresseIp { get; set; } = new();
}

public class EchecLoginDto
{
    public string Login { get; set; } = string.Empty;
    /// <summary>Faux = login inexistant : signe typique d'un balayage de logins.</summary>
    public bool LoginExistant { get; set; }
    public int Echecs { get; set; }
    public DateTime DerniereTentative { get; set; }
}

public class EchecAdresseIpDto
{
    public string AdresseIp { get; set; } = string.Empty;
    public int Echecs { get; set; }
    public int Bloquees { get; set; }
    public int LoginsDistincts { get; set; }
    public DateTime DerniereTentative { get; set; }
}

// ---------- 4 bis. Connexions des sept derniers jours ----------

[XmlRoot("Connexions")]
public class ConnexionsDto
{
    /// <summary>Sept jours de l'agence, du plus ancien à aujourd'hui ; un jour sans connexion est présent, à zéro.</summary>
    [XmlArray("Jours"), XmlArrayItem("Jour")]
    public List<ConnexionsJourDto> Jours { get; set; } = [];

    /// <summary>Identifiants les plus refusés d'abord, dix au plus.</summary>
    [XmlArray("ComptesVises"), XmlArrayItem("Compte")]
    public List<CompteViseDto> ComptesVises { get; set; } = [];
}

public class ConnexionsJourDto
{
    /// <summary>Jour de l'agence, « 2026-12-24 ».</summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>Mot de passe et second facteur acceptés.</summary>
    public int Reussies { get; set; }

    /// <summary>Mot de passe ou code refusé, compte verrouillé, limite de débit atteinte.</summary>
    public int Refusees { get; set; }

    /// <summary>Parmi les refusées, celles que la limite de débit a arrêtées : l'identifiant tenté n'est pas connu.</summary>
    public int Bloquees { get; set; }
}

public class CompteViseDto
{
    public string Login { get; set; } = string.Empty;
    /// <summary>Faux = login inexistant.</summary>
    public bool LoginExistant { get; set; }
    public int Refus { get; set; }
    public DateTime DernierRefus { get; set; }
}

// ---------- 6 bis. Vérification d'un export ----------

[XmlRoot("VerificationExport")]
public class VerificationExportDto
{
    /// <summary>
    /// Vrai si le contenu est intact et vient de l'API : empreinte HMAC juste (export actuel), ou empreinte SHA-256 juste
    /// ET présente au journal d'audit (export d'avant la clé).
    /// </summary>
    public bool Authentique { get; set; }
    public string Verdict { get; set; } = string.Empty;
    public bool ContenuIntact { get; set; }
    public bool EnregistreAuJournal { get; set; }
    public string? EmpreinteFichier { get; set; }
    public string EmpreinteRecalculee { get; set; } = string.Empty;
    public int NombreEntrees { get; set; }
    public DateTime? ExporteLe { get; set; }
    public string? ExportePar { get; set; }

    /// <summary>Filtres déclarés par le fichier (« q=…;sensible=true;famille=refus ») ; null pour un export complet de la période.</summary>
    public string? Filtres { get; set; }

    /// <summary>Algorithme de l'empreinte vérifiée : HMAC-SHA256 (export actuel) ou SHA-256 (export d'avant la clé).</summary>
    public string Algorithme { get; set; } = string.Empty;
}

// ---------- 7. Paramètres appliqués ----------

[XmlRoot("Parametres")]
public class ParametresDto
{
    [XmlElement("Parametre")]
    public List<ParametreDto> Elements { get; set; } = new();
}

[XmlType("Parametre")]
public class ParametreDto
{
    public string Categorie { get; set; } = string.Empty;

    /// <summary>Chemin du réglage (« Guichet:SeuilValidation »).</summary>
    public string Cle { get; set; } = string.Empty;

    public string Libelle { get; set; } = string.Empty;

    /// <summary>Valeur en texte invariant (point décimal, true / false) : l'écran la met en forme.</summary>
    public string Valeur { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>D'où vient le réglage : une section d'options modifiable dans la configuration, ou une constante du code.</summary>
    public SourceParametre Source { get; set; }
}

/// <summary>Source d'un paramètre : <see cref="Configuration"/> (modifiable sans recompiler) ou <see cref="Code"/> (constante).</summary>
public enum SourceParametre
{
    Configuration,
    Code
}
