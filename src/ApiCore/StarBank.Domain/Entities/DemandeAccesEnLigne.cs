using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Domain.Entities;

/// <summary>Demande d'accès en ligne d'un client, traitée par un conseiller (activation ou refus, une seule fois).</summary>
public class DemandeAccesEnLigne
{
    public const string CodeDejaTraitee = "DemandeDejaTraitee";

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Client? Client { get; set; }

    public DateTime RecueLe { get; set; } = DateTime.UtcNow;

    /// <summary>« Agence » pour une demande saisie par un conseiller, « Application StarBank » pour une demande du client.</summary>
    public string Canal { get; set; } = "Agence";

    /// <summary>La pièce d'identité du client était enregistrée au moment de la demande.</summary>
    public bool IdentiteVerifiee { get; set; }

    public StatutDemandeAcces Statut { get; private set; } = StatutDemandeAcces.EnAttente;
    public Guid? TraiteeParId { get; private set; }
    public Employe? TraiteePar { get; set; }
    public DateTime? TraiteeLe { get; private set; }
    public string? Motif { get; private set; }

    public void Traiter(StatutDemandeAcces decision, Guid employeId, DateTime le, string motif)
    {
        if (Statut != StatutDemandeAcces.EnAttente)
            throw new DomainException("Cette demande d'accès en ligne a déjà été traitée.", CodeDejaTraitee);
        if (decision == StatutDemandeAcces.EnAttente)
            throw new DomainException("La décision doit être une activation ou un refus.");
        Statut = decision;
        TraiteeParId = employeId;
        TraiteeLe = le;
        Motif = motif;
    }
}
