using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StarBank.Portail.Demandes;
using StarBank.Portail.Identite;

namespace StarBank.Portail.Donnees;

/// <summary>
/// Base db-portail. Trois schémas, pour des droits différents : « projection » (lecture seule pour le portail),
/// « identite » (mots de passe, second facteur et sessions) et « demandes » (déposées ici, relevées par l'API).
/// </summary>
public class PortailDbContext(DbContextOptions<PortailDbContext> options) : IdentityUserContext<Utilisateur, Guid>(options)
{
    public DbSet<ClientProjete> Clients => Set<ClientProjete>();
    public DbSet<CompteProjete> Comptes => Set<CompteProjete>();
    public DbSet<OperationProjetee> Operations => Set<OperationProjetee>();
    public DbSet<Releve> Releves => Set<Releve>();
    public DbSet<SessionClient> Sessions => Set<SessionClient>();
    public DbSet<DemandeOuverture> Demandes => Set<DemandeOuverture>();
    public DbSet<EssaisActivation> EssaisActivation => Set<EssaisActivation>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.HasDefaultSchema("identite");

        b.Entity<Utilisateur>(e =>
        {
            e.HasIndex(u => u.ClientId).IsUnique();
            e.Property(u => u.DernierCode).HasMaxLength(6);
        });
        b.Entity<SessionClient>(e =>
        {
            e.HasKey(s => s.Empreinte);
            e.Property(s => s.Empreinte).HasMaxLength(64);
            e.Property(s => s.Etape).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Utilisateur>().WithMany().HasForeignKey(s => s.UtilisateurId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<EssaisActivation>(e =>
        {
            e.HasKey(x => x.ClientId);
            e.Property(x => x.CodeEmpreinte).HasMaxLength(64);
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        b.Entity<DemandeOuverture>(e =>
        {
            e.ToTable("Ouvertures", "demandes");
            e.HasIndex(d => d.Cle).IsUnique();
            e.HasIndex(d => d.Reference).IsUnique();
            e.HasIndex(d => d.ReleveeLe);
            e.Property(d => d.Reference).HasMaxLength(20);
            e.Property(d => d.Pays).HasMaxLength(2);
            e.Property(d => d.Civilite).HasConversion<string>().HasMaxLength(10);
            e.Property(d => d.Prenom).HasMaxLength(100);
            e.Property(d => d.Nom).HasMaxLength(100);
            e.Property(d => d.Courriel).HasMaxLength(254);
            e.Property(d => d.Telephone).HasMaxLength(15);
            e.Property(d => d.Ville).HasMaxLength(100);
            e.Property(d => d.VersionAccords).HasMaxLength(20);
        });

        b.Entity<ClientProjete>(e =>
        {
            e.ToTable("Clients", "projection");
            e.HasIndex(c => c.NumeroClient).IsUnique();
            e.Property(c => c.NumeroClient).HasMaxLength(20);
            e.Property(c => c.Civilite).HasConversion<string>().HasMaxLength(10);
            e.Property(c => c.Prenom).HasMaxLength(100);
            e.Property(c => c.Nom).HasMaxLength(100);
            e.Property(c => c.Acces).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.CodeEmpreinte).HasMaxLength(64);
        });
        b.Entity<CompteProjete>(e =>
        {
            e.ToTable("Comptes", "projection");
            e.HasIndex(c => c.ClientId);
            e.Property(c => c.Numero).HasMaxLength(34);
            e.Property(c => c.Intitule).HasMaxLength(60);
            e.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Solde).HasPrecision(18, 2);
            e.Property(c => c.Devise).HasMaxLength(3);
        });
        b.Entity<Releve>(e =>
        {
            e.ToTable("Releve", "projection");
            e.Property(r => r.Id).ValueGeneratedNever();
        });
        b.Entity<OperationProjetee>(e =>
        {
            e.ToTable("Operations", "projection");
            e.HasKey(o => new { o.TransactionId, o.CompteId });
            e.HasIndex(o => new { o.CompteId, o.Date });
            e.Property(o => o.Reference).HasMaxLength(40);
            e.Property(o => o.Libelle).HasMaxLength(255);
            e.Property(o => o.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(o => o.Montant).HasPrecision(18, 2);
        });
    }
}
