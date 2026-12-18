using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence;

public class StarBankDbContext(DbContextOptions<StarBankDbContext> options) : DbContext(options), IStarBankDbContext
{
    public DbSet<Employe> Employes => Set<Employe>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Compte> Comptes => Set<Compte>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<JournalAudit> JournauxAudit => Set<JournalAudit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(StarBankDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Montants : 18 chiffres dont 2 décimales
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
