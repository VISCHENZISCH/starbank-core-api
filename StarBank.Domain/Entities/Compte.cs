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
