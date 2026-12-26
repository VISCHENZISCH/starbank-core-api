using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class CaisseConfiguration : IEntityTypeConfiguration<Caisse>
{
    public void Configure(EntityTypeBuilder<Caisse> builder)
    {
        builder.ToTable("Caisses");
        builder.HasKey(c => c.Id);

        // Une seule caisse par guichetier et par jour : elle ne se rouvre pas le même jour.
        builder.HasIndex(c => new { c.GuichetierId, c.Jour }).IsUnique();

        // Concurrence optimiste (xmin) : une opération et une clôture simultanées ne passent pas toutes les deux (409).
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasOne(c => c.Guichetier)
            .WithMany()
            .HasForeignKey(c => c.GuichetierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.ClotureePar)
            .WithMany()
            .HasForeignKey(c => c.ClotureeParId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(c => c.EcartMotif).HasMaxLength(500);
        builder.HasOne(c => c.EcartExpliquePar)
            .WithMany()
            .HasForeignKey(c => c.EcartExpliqueParId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
