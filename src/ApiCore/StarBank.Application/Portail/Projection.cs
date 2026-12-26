using StarBank.Domain.Enums;

namespace StarBank.Application.Portail;

// Tables de db-portail vues par l'API. Le portail (src/Portail) en est le propriétaire et crée leur structure ; un test de
// contrat compare les deux modèles. L'API ne référence aucun projet du portail.

/// <summary>Client qui a un accès en ligne. Table projection.Clients.</summary>
public class ClientProjete
{
    public Guid Id { get; set; }
    public string NumeroClient { get; set; } = string.Empty;
    public Civilite? Civilite { get; set; }
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public EtatAcces Acces { get; set; }
    public string? CodeEmpreinte { get; set; }
    public DateTime? CodeExpireLe { get; set; }
}

/// <summary>Table projection.Comptes.</summary>
public class CompteProjete
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public string Numero { get; set; } = string.Empty;
    public string Intitule { get; set; } = string.Empty;
    public TypeCompte Type { get; set; }
    public decimal Solde { get; set; }
    public string Devise { get; set; } = string.Empty;
    public bool Bloque { get; set; }
}

/// <summary>Opération vue d'un compte : un virement entre deux comptes donne deux lignes. Table projection.Operations.</summary>
public class OperationProjetee
{
    public Guid TransactionId { get; set; }
    public Guid CompteId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Libelle { get; set; } = string.Empty;
    public TypeTransaction Type { get; set; }

    /// <summary>Positif au crédit, négatif au débit.</summary>
    public decimal Montant { get; set; }
    public DateTime Date { get; set; }
}

/// <summary>Une seule ligne : moment où l'API a lu les soldes copiés. Table projection.Releve.</summary>
public class Releve
{
    public const int Unique = 1;

    public int Id { get; set; } = Unique;
    public DateTime Le { get; set; }
}

/// <summary>Ce que l'API lit des identités web : ni mot de passe, ni secret. Trois colonnes de identite.AspNetUsers.</summary>
public class ConnexionClient
{
    public Guid ClientId { get; set; }
    public DateTime? DerniereConnexion { get; set; }
    public bool TwoFactorEnabled { get; set; }
}

/// <summary>Demande déposée depuis le site, à relever. Table demandes.Ouvertures.</summary>
public class OuvertureDeposee
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Pays { get; set; } = string.Empty;
    public Civilite Civilite { get; set; }
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public DateOnly DateNaissance { get; set; }
    public string Courriel { get; set; } = string.Empty;
    public string Telephone { get; set; } = string.Empty;
    public string Ville { get; set; } = string.Empty;
    public string VersionAccords { get; set; } = string.Empty;
    public DateTime RecueLe { get; set; }

    /// <summary>Posé par l'API une fois la demande enregistrée chez elle ; la ligne est effacée peu après.</summary>
    public DateTime? ReleveeLe { get; set; }
}
