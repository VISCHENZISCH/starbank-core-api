using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using StarBank.Domain.Entities;

namespace StarBank.Application.Abstractions;

public interface IStarBankDbContext
{
    DbSet<Employe> Employes { get; }
    DbSet<Client> Clients { get; }
    DbSet<Compte> Comptes { get; }
    DbSet<Transaction> Transactions { get; }
    DbSet<Caisse> Caisses { get; }
    DbSet<ControleSoldes> ControlesSoldes { get; }
    DbSet<JournalAudit> JournauxAudit { get; }
    DbSet<SessionEmploye> Sessions { get; }
    DbSet<AccesEnLigne> AccesEnLigne { get; }
    DbSet<DemandeAccesEnLigne> DemandesAcces { get; }
    DbSet<DemandeOuverture> DemandesOuverture { get; }
    DbSet<AvatarEmploye> Avatars { get; }
    DbSet<CourrielAEnvoyer> Courriels { get; }

    DatabaseFacade Database { get; }
    ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
