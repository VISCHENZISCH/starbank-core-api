using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Domain.Entities;
using StarBank.Domain.Common;

namespace StarBank.Infrastructure.Persistence;

public class StarBankDbContext(DbContextOptions<StarBankDbContext> options) : DbContext(options), IStarBankDbContext
{
    public DbSet<Employe> Employes => Set<Employe>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Compte> Comptes => Set<Compte>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Caisse> Caisses => Set<Caisse>();
    public DbSet<ControleSoldes> ControlesSoldes => Set<ControleSoldes>();
    public DbSet<JournalAudit> JournauxAudit => Set<JournalAudit>();
    public DbSet<SessionEmploye> Sessions => Set<SessionEmploye>();
    public DbSet<AccesEnLigne> AccesEnLigne => Set<AccesEnLigne>();
    public DbSet<DemandeAccesEnLigne> DemandesAcces => Set<DemandeAccesEnLigne>();
    public DbSet<DemandeOuverture> DemandesOuverture => Set<DemandeOuverture>();
    public DbSet<AvatarEmploye> Avatars => Set<AvatarEmploye>();
    public DbSet<CourrielAEnvoyer> Courriels => Set<CourrielAEnvoyer>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TenirRechercheAJour();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TenirRechercheAJour();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>NomRecherche (prénom + nom, minuscules sans accents) et TelephoneChiffres suivent chaque client ajouté ou modifié.</summary>
    private void TenirRechercheAJour()
    {
        foreach (var entree in ChangeTracker.Entries<Client>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            entree.Entity.NomRecherche = Texte.PourRecherche($"{entree.Entity.Prenom} {entree.Entity.Nom}");
            entree.Entity.TelephoneChiffres = Texte.Chiffres(entree.Entity.Telephone);
        }
    }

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
