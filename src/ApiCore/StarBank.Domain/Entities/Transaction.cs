using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Domain.Entities;

public class Transaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Reference { get; set; } = string.Empty;
    public TypeTransaction Type { get; set; }
    public decimal Montant { get; set; }
    public string Libelle { get; set; } = string.Empty;
    public DateTime DateOperation { get; set; } = DateTime.UtcNow;
    public StatutTransaction Statut { get; private set; } = StatutTransaction.EnAttente;

    /// <summary>Renseigné lorsque la transaction est rejetée.</summary>
    public string? MotifRejet { get; private set; }

    // Compte source (1)
    public Guid CompteSourceId { get; set; }
    public Compte? CompteSource { get; set; }

    // Compte destination (0..1) — utilisé pour les virements
    public Guid? CompteDestinationId { get; set; }
    public Compte? CompteDestination { get; set; }

    // Employé initiateur (1)
    public Guid EmployeId { get; set; }
    public Employe? Employe { get; set; }

    public void Valider()
    {
        VerifierEnAttente();
        Statut = StatutTransaction.Validee;
    }

    public void Rejeter(string motif)
    {
        if (string.IsNullOrWhiteSpace(motif))
            throw new DomainException("Un motif de rejet est requis.");
        VerifierEnAttente();
        Statut = StatutTransaction.Rejetee;
        MotifRejet = motif;
    }

    private void VerifierEnAttente()
    {
        if (Statut != StatutTransaction.EnAttente)
            throw new DomainException($"La transaction {Reference} a déjà été traitée ({Statut}).");
    }
}
