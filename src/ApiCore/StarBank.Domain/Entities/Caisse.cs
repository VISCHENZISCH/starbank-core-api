using StarBank.Domain.Exceptions;

namespace StarBank.Domain.Entities;

/// <summary>Caisse d'un guichetier pour un jour de l'agence (une seule par guichetier et par jour : elle ne se rouvre pas).</summary>
public class Caisse
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GuichetierId { get; set; }
    public Employe? Guichetier { get; set; }

    /// <summary>Jour de l'agence (UTC+1).</summary>
    public DateOnly Jour { get; set; }

    public decimal FondsOuverture { get; set; }
    public DateTime OuverteLe { get; set; }
    public DateTime? ClotureeLe { get; private set; }
    public decimal? EspecesComptees { get; private set; }

    /// <summary>Espèces que la caisse devait contenir à la clôture (figées : l'écart ne bouge plus ensuite).</summary>
    public decimal? EspecesAttenduesCloture { get; private set; }

    /// <summary>Dernière opération saisie : toucher la ligne de la caisse fait entrer en conflit (xmin) une opération et une clôture simultanées.</summary>
    public DateTime? DerniereOperationLe { get; private set; }

    /// <summary>Explication de l'écart par un comptable (jamais le guichetier de la caisse) ; nulle tant qu'il n'est pas expliqué.</summary>
    public string? EcartMotif { get; private set; }
    public Guid? EcartExpliqueParId { get; private set; }
    public Employe? EcartExpliquePar { get; set; }
    public DateTime? EcartExpliqueLe { get; private set; }

    public bool EstCloturee => ClotureeLe is not null;

    public void NoterOperation(DateTime le) => DerniereOperationLe = le;

    public void Cloturer(decimal comptees, decimal attendues, DateTime le)
    {
        if (EstCloturee)
            throw new DomainException("La caisse de ce jour est déjà clôturée.", "CaisseCloturee");
        if (comptees < 0)
            throw new DomainException("Les espèces comptées ne peuvent pas être négatives.");
        EspecesComptees = comptees;
        EspecesAttenduesCloture = attendues;
        ClotureeLe = le;
    }

    /// <summary>L'écart lui-même ne change pas : on dit seulement d'où il vient.</summary>
    public void ExpliquerEcart(Guid comptableId, string motif, DateTime le)
    {
        if (!EstCloturee || EspecesComptees == EspecesAttenduesCloture || EcartExpliqueLe is not null)
            throw new DomainException("Cette caisse n'a pas ou plus d'écart à expliquer.", "SansEcart");
        EcartMotif = motif;
        EcartExpliqueParId = comptableId;
        EcartExpliqueLe = le;
    }
}
