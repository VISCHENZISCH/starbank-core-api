using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class CompteConfiguration : IEntityTypeConfiguration<Compte>
{
    public void Configure(EntityTypeBuilder<Compte> builder)
    {
        builder.ToTable("Comptes");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.NumeroCompte).HasMaxLength(34).IsRequired();
        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Solde);
        builder.Property(c => c.Devise).HasMaxLength(3).IsFixedLength().IsRequired();

        builder.Property(c => c.Intitule).HasMaxLength(60).IsRequired();
        builder.Property(c => c.Justificatif).HasMaxLength(40);
        builder.HasIndex(c => c.NumeroCompte).IsUnique();
        builder.HasIndex(c => c.ClientId);
        builder.HasIndex(c => c.CleCreation).IsUnique().HasFilter("\"CleCreation\" IS NOT NULL");

        // Concurrence optimiste sur le solde : colonne système PostgreSQL xmin.
        // Deux validations simultanées sur le même compte → la seconde échoue au lieu d'écraser le solde.
        builder.Property<uint>("Version").IsRowVersion();

        // Client 1 -- possède --> 1..* Compte (pas de suppression en cascade)
        builder.HasOne(c => c.Client)
            .WithMany(cl => cl.Comptes)
            .HasForeignKey(c => c.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
