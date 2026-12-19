using Microsoft.EntityFrameworkCore;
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
    DbSet<JournalAudit> JournauxAudit { get; }
    DbSet<SessionEmploye> Sessions { get; }

    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
