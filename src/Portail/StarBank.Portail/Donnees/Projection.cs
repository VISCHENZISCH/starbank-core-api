namespace StarBank.Portail.Donnees;

// Copie poussée par l'API (CoreSync). Le portail la lit et n'y écrit jamais.

public enum EtatAcces { Actif, Gele }

public enum TypeCompte { Courant, Epargne, Professionnel }

public enum TypeOperation { Depot, Retrait, Virement }

public enum Civilite { Monsieur, Madame }

public class ClientProjete
{
    public Guid Id { get; set; }
    public string NumeroClient { get; set; } = string.Empty;

    /// <summary>Vide pour un professionnel, ou tant que la banque ne la connaît pas.</summary>
    public Civilite? Civilite { get; set; }
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public EtatAcces Acces { get; set; }

    /// <summary>Empreinte du dernier code d'activation, calculée avec la clé réservée au portail ; jamais le code.</summary>
    public string? CodeEmpreinte { get; set; }
    public DateTime? CodeExpireLe { get; set; }
}

public class CompteProjete
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public string Numero { get; set; } = string.Empty;
    public string Intitule { get; set; } = string.Empty;
    public TypeCompte Type { get; set; }
    public decimal Solde { get; set; }
    public string Devise { get; set; } = "XOF";
    public bool Bloque { get; set; }
}

/// <summary>Une seule ligne : moment où l'API a lu les soldes. Si CoreSync s'arrête, le client voit une date ancienne, pas un solde trompeur.</summary>
public class Releve
{
    public const int Unique = 1;

    public int Id { get; set; } = Unique;
    public DateTime Le { get; set; }
}

/// <summary>Opération exécutée, vue d'un compte : un virement entre deux comptes donne deux lignes.</summary>
public class OperationProjetee
{
    public Guid TransactionId { get; set; }
    public Guid CompteId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Libelle { get; set; } = string.Empty;
    public TypeOperation Type { get; set; }

    /// <summary>Positif au crédit, négatif au débit.</summary>
    public decimal Montant { get; set; }
    public DateTime Date { get; set; }
}
