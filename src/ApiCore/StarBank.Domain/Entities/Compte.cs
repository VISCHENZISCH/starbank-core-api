using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Domain.Entities;

public class Compte
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NumeroCompte { get; set; } = string.Empty;
    public TypeCompte Type { get; set; }

    /// <summary>Modifiable uniquement via <see cref="Crediter"/> et <see cref="Debiter"/>.</summary>
    public decimal Solde { get; private set; }

    public string Devise { get; set; } = "XOF";
    public DateTime DateOuverture { get; set; } = DateTime.UtcNow;
    public bool Bloque { get; set; }

    /// <summary>Libellé donné à l'ouverture (60 caractères au plus) ; vide pour un compte ouvert avant le lot Conseil.</summary>
    public string Intitule { get; set; } = string.Empty;

    /// <summary>
    /// Dépôt initial en espèces promis à l'ouverture et pas encore encaissé : le compte est à 0 jusqu'à ce que le guichet
    /// exécute un dépôt ordinaire, qui efface l'attente. Null quand rien n'est attendu.
    /// </summary>
    public decimal? DepotInitialAttendu { get; set; }

    /// <summary>Référence du justificatif fourni à l'ouverture (RCCM d'un compte professionnel), 40 caractères au plus.</summary>
    public string? Justificatif { get; set; }

    /// <summary>Clé d'idempotence de l'ouverture : un second envoi avec la même clé renvoie ce compte.</summary>
    public Guid? CleCreation { get; set; }

    // Propriétaire (Client 1)
    public Guid ClientId { get; set; }
    public Client? Client { get; set; }

    // Compte 1 -- compte source --> 0..* Transaction
    public ICollection<Transaction> TransactionsSortantes { get; set; } = new List<Transaction>();

    // Compte 0..1 -- compte destination --> 0..* Transaction
    public ICollection<Transaction> TransactionsEntrantes { get; set; } = new List<Transaction>();

    public void Crediter(decimal montant)
    {
        VerifierOperation(montant);
        Solde += montant;
    }

    public void Debiter(decimal montant)
    {
        VerifierOperation(montant);
        if (montant > Solde)
            throw new DomainException($"Solde insuffisant sur le compte {NumeroCompte}.");
        Solde -= montant;
    }

    private void VerifierOperation(decimal montant)
    {
        if (montant <= 0)
            throw new DomainException("Le montant doit être strictement positif.");
        if (Bloque)
            throw new DomainException($"Le compte {NumeroCompte} est bloqué.");
    }
}
