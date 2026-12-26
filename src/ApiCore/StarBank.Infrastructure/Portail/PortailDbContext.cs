using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Portail;

namespace StarBank.Infrastructure.Portail;

/// <summary>
/// db-portail vue par l'API : seulement les tables et les colonnes dont CoreSync a besoin. Aucune migration ici : le portail
/// possède la structure (StarBank.Portail.Donnees.PortailDbContext), et un test de contrat compare les deux.
/// </summary>
public class PortailDbContext(DbContextOptions<PortailDbContext> options) : DbContext(options), IPortailDbContext
{
    public DbSet<ClientProjete> Clients => Set<ClientProjete>();
    public DbSet<CompteProjete> Comptes => Set<CompteProjete>();
    public DbSet<OperationProjetee> Operations => Set<OperationProjetee>();
    public DbSet<Releve> Releves => Set<Releve>();
    public DbSet<ConnexionClient> Connexions => Set<ConnexionClient>();
    public DbSet<OuvertureDeposee> Ouvertures => Set<OuvertureDeposee>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<ClientProjete>(e =>
        {
            e.ToTable("Clients", "projection");
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.Civilite).HasConversion<string>();
            e.Property(c => c.Acces).HasConversion<string>();
        });
        b.Entity<CompteProjete>(e =>
        {
            e.ToTable("Comptes", "projection");
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.Type).HasConversion<string>();
            e.Property(c => c.Solde).HasPrecision(18, 2);
        });
        b.Entity<OperationProjetee>(e =>
        {
            e.ToTable("Operations", "projection");
            e.HasKey(o => new { o.TransactionId, o.CompteId });
            e.Property(o => o.Type).HasConversion<string>();
            e.Property(o => o.Montant).HasPrecision(18, 2);
        });
        b.Entity<Releve>(e =>
        {
            e.ToTable("Releve", "projection");
            e.Property(r => r.Id).ValueGeneratedNever();
        });
        b.Entity<ConnexionClient>(e =>
        {
            e.ToTable("AspNetUsers", "identite");
            e.HasKey(c => c.ClientId);
        });
        b.Entity<OuvertureDeposee>(e =>
        {
            e.ToTable("Ouvertures", "demandes");
            e.Property(o => o.Id).ValueGeneratedNever();
            e.Property(o => o.Civilite).HasConversion<string>();
        });
    }
}
