using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class DemandeAccesEnLigneConfiguration : IEntityTypeConfiguration<DemandeAccesEnLigne>
{
    public void Configure(EntityTypeBuilder<DemandeAccesEnLigne> builder)
    {
        builder.ToTable("DemandesAcces");
        builder.HasKey(d => d.Id);

        builder.Property(d => d.Canal).HasMaxLength(50).IsRequired();
        // Jeton de concurrence : deux conseillers qui traitent la même demande en même temps → le second reçoit un 409.
        builder.Property(d => d.Statut).HasConversion<string>().HasMaxLength(10).IsConcurrencyToken();
        builder.Property(d => d.Motif).HasMaxLength(500);

        builder.HasIndex(d => d.ClientId);
        // Une seule demande en attente par client : deux créations simultanées → la seconde reçoit 409 DemandeEnCours.
        builder.HasIndex(d => d.ClientId, "IX_DemandesAcces_ClientId_EnAttente").IsUnique().HasFilter("\"Statut\" = 'EnAttente'");
        builder.HasIndex(d => d.Statut);

        builder.HasOne(d => d.Client)
            .WithMany()
            .HasForeignKey(d => d.ClientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.TraiteePar)
            .WithMany()
            .HasForeignKey(d => d.TraiteeParId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
