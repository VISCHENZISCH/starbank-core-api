using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class DemandeOuvertureConfiguration : IEntityTypeConfiguration<DemandeOuverture>
{
    public void Configure(EntityTypeBuilder<DemandeOuverture> builder)
    {
        builder.ToTable("DemandesOuverture");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever(); // donné par le portail

        builder.Property(d => d.Reference).HasMaxLength(20);
        builder.Property(d => d.Pays).HasMaxLength(2);
        builder.Property(d => d.Civilite).HasConversion<string>().HasMaxLength(10);
        builder.Property(d => d.Prenom).HasMaxLength(100);
        builder.Property(d => d.Nom).HasMaxLength(100);
        builder.Property(d => d.Email).HasMaxLength(255);
        builder.Property(d => d.Telephone).HasMaxLength(15);
        builder.Property(d => d.Ville).HasMaxLength(100);
        builder.Property(d => d.VersionAccords).HasMaxLength(20);
        // Jeton de concurrence : deux conseillers qui traitent la même demande en même temps → le second reçoit un 409.
        builder.Property(d => d.Statut).HasConversion<string>().HasMaxLength(10).IsConcurrencyToken();
        builder.Property(d => d.Motif).HasMaxLength(500);

        builder.HasIndex(d => d.RecueLe).HasFilter("\"Statut\" = 'EnAttente'");

        builder.HasOne(d => d.TraiteePar).WithMany().HasForeignKey(d => d.TraiteeParId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(d => d.Client).WithMany().HasForeignKey(d => d.ClientId).OnDelete(DeleteBehavior.Restrict);
    }
}
