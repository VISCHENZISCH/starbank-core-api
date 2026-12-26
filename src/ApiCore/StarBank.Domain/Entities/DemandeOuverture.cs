using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Domain.Entities;

/// <summary>
/// Demande d'ouverture de compte faite sur le site public, relevée dans db-portail. Rien n'y est vérifié : un conseiller
/// contrôle la pièce d'identité, puis crée le client ou refuse, une seule fois. Une fois la demande traitée, les données
/// personnelles sont effacées d'ici : celles d'un client accepté vivent dans sa fiche.
/// </summary>
public class DemandeOuverture
{
    public const string CodeDejaTraitee = "DemandeDejaTraitee";

    /// <summary>Identifiant donné par le portail : une demande relevée deux fois n'est enregistrée qu'une fois.</summary>
    public Guid Id { get; set; }

    /// <summary>« DEM-XXXXXXXX », la référence montrée au demandeur.</summary>
    public string Reference { get; set; } = string.Empty;
    public string Pays { get; set; } = string.Empty;
    public Civilite? Civilite { get; set; }
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public DateOnly? DateNaissance { get; set; }
    public string Email { get; set; } = string.Empty;

    /// <summary>Chiffres seulement, indicatif compris.</summary>
    public string Telephone { get; set; } = string.Empty;
    public string Ville { get; set; } = string.Empty;

    /// <summary>Version des accords cochés sur le site ; gardée après le traitement, comme preuve.</summary>
    public string VersionAccords { get; set; } = string.Empty;
    public DateTime RecueLe { get; set; }

    public StatutOuverture Statut { get; private set; } = StatutOuverture.EnAttente;
    public Guid? TraiteeParId { get; private set; }
    public Employe? TraiteePar { get; set; }
    public DateTime? TraiteeLe { get; private set; }

    /// <summary>Motif du refus ; null pour une demande acceptée.</summary>
    public string? Motif { get; private set; }

    /// <summary>Client créé à partir de la demande.</summary>
    public Guid? ClientId { get; private set; }
    public Client? Client { get; set; }

    public void VerifierEnAttente()
    {
        if (Statut != StatutOuverture.EnAttente)
            throw new DomainException("Cette demande d'ouverture a déjà été traitée.", CodeDejaTraitee);
    }

    public void Accepter(Guid clientId, Guid employeId, DateTime le)
    {
        Traiter(StatutOuverture.Acceptee, employeId, le);
        ClientId = clientId;
    }

    public void Refuser(Guid employeId, DateTime le, string motif)
    {
        if (string.IsNullOrWhiteSpace(motif)) throw new DomainException("Un motif de refus est requis.");
        Traiter(StatutOuverture.Refusee, employeId, le);
        Motif = motif.Trim();
    }

    private void Traiter(StatutOuverture statut, Guid employeId, DateTime le)
    {
        VerifierEnAttente();
        Statut = statut;
        TraiteeParId = employeId;
        TraiteeLe = le;
        Prenom = Nom = Email = Telephone = Ville = string.Empty;
        DateNaissance = null;
        Civilite = null;
    }
}
