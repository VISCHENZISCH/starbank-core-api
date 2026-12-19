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

    /// <summary>Motif de la décision : obligatoire pour un rejet, facultatif pour une validation.</summary>
    public string? MotifDecision { get; private set; }

    /// <summary>Clé d'idempotence d'une saisie au guichet : un second envoi avec la même clé renvoie cette transaction.</summary>
    public Guid? CleIdempotence { get; set; }

    /// <summary>Motif saisi avec l'opération (obligatoire au-delà du seuil de validation) ; distinct du motif de la décision.</summary>
    public string? MotifSaisie { get; set; }

    // Caisse du guichetier (0..1) : renseignée pour les opérations du guichet
    public Guid? CaisseId { get; set; }
    public Caisse? Caisse { get; set; }

    /// <summary>Comptable qui a validé ou rejeté (jamais celui qui a saisi : principe des quatre yeux).</summary>
    public Guid? DecideParId { get; private set; }
    public Employe? DecidePar { get; set; }

    /// <summary>Date de la décision (UTC).</summary>
    public DateTime? DecideLe { get; private set; }

    // Compte source (1)
    public Guid CompteSourceId { get; set; }
    public Compte? CompteSource { get; set; }

    // Compte destination (0..1) — utilisé pour les virements
    public Guid? CompteDestinationId { get; set; }
    public Compte? CompteDestination { get; set; }

    // Employé initiateur (1)
    public Guid EmployeId { get; set; }
    public Employe? Employe { get; set; }

    /// <summary>Opération du guichet sous le seuil : EnAttente vers Executee, sans décideur (donc sans quatre yeux ni DecideLe).</summary>
    public void Executer(DateTime le)
    {
        if (Statut != StatutTransaction.EnAttente)
            throw new DomainException($"La transaction {Reference} a déjà été traitée ({Statut}).");
        Statut = StatutTransaction.Executee;
        DateOperation = le;
    }

    public void Valider(Guid decideurId, DateTime le, string? motif = null)
    {
        VerifierDecision(decideurId, "valider");
        Decider(StatutTransaction.Validee, decideurId, le, string.IsNullOrWhiteSpace(motif) ? null : motif.Trim());
    }

    public void Rejeter(Guid decideurId, DateTime le, string motif)
    {
        if (string.IsNullOrWhiteSpace(motif))
            throw new DomainException("Un motif de rejet est requis.");
        VerifierDecision(decideurId, "rejeter");
        Decider(StatutTransaction.Rejetee, decideurId, le, motif.Trim());
    }

    private void Decider(StatutTransaction statut, Guid decideurId, DateTime le, string? motif)
    {
        Statut = statut;
        DecideParId = decideurId;
        DecideLe = le;
        MotifDecision = motif;
    }

    /// <summary>Déjà traitée d'abord (message utile au second comptable), puis quatre yeux.</summary>
    private void VerifierDecision(Guid decideurId, string action)
    {
        if (Statut != StatutTransaction.EnAttente)
            throw new DomainException($"La transaction {Reference} a déjà été traitée ({Statut}).");
        if (decideurId == EmployeId)
            throw new DomainException($"Vous ne pouvez pas {action} une opération que vous avez saisie.");
    }
}
