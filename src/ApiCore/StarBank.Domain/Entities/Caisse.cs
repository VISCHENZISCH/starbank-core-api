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
}
