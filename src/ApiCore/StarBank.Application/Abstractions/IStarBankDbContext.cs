using Microsoft.EntityFrameworkCore;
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

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
