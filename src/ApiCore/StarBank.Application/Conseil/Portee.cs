using StarBank.Application.Common;

namespace StarBank.Application.Conseil;

/// <summary>Employé qui agit : un conseiller ne voit que son portefeuille, l'administrateur voit tous les portefeuilles.</summary>
public sealed record ActeurConseil(Guid Id, bool EstAdministrateur)
{
    /// <summary>Portée d'une route « api/conseillers/{id}/... » : seul l'administrateur peut viser un autre portefeuille (403 sinon).</summary>
    public Portee PorteeDe(Guid conseillerId)
    {
        if (EstAdministrateur)
            return conseillerId == Id || conseillerId == Guid.Empty ? Portee.Tous : new Portee(false, conseillerId);
        return conseillerId == Id ? new Portee(false, Id) : throw new AccesRefuseException("Un conseiller ne consulte que son propre portefeuille.");
    }

    /// <summary>Portée d'une action sur un client précis : le portefeuille du conseiller, tous les clients pour l'administrateur.</summary>
    public Portee PorteeAction() => EstAdministrateur ? Portee.Tous : new Portee(false, Id);
}

/// <summary>Clients visibles : tous, ou ceux d'un conseiller (<see cref="ConseillerId"/>).</summary>
public sealed record Portee(bool ToutLeMonde, Guid? ConseillerId)
{
    public static Portee Tous { get; } = new(true, null);

    /// <summary>
    /// Portée des routes partagées api/clients et api/comptes : un conseiller y est limité à son portefeuille (hors portefeuille : 404),
    /// le guichetier, le comptable et l'administrateur gardent la consultation de tous les clients.
    /// </summary>
    public static Portee DeConsultation(Guid employeId, bool estConseiller) => estConseiller ? new Portee(false, employeId) : Tous;
}
