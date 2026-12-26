using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class ClientConfiguration : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> builder)
    {
        builder.ToTable("Clients");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.NumeroClient).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Nom).HasMaxLength(100).IsRequired();
        builder.Property(c => c.Prenom).HasMaxLength(100).IsRequired();
        builder.Property(c => c.Civilite).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Email).HasMaxLength(255);
        builder.Property(c => c.Telephone).HasMaxLength(20);

        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TypePiece).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.PieceEmpreinte).HasMaxLength(64);
        builder.Property(c => c.PieceFin).HasMaxLength(4);
        builder.Property(c => c.NomRecherche).HasMaxLength(201).IsRequired();
        builder.Property(c => c.Adresse).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Rccm).HasMaxLength(40);
        builder.Property(c => c.TelephoneChiffres).HasMaxLength(20).IsRequired();

        builder.HasIndex(c => c.TelephoneChiffres);
        builder.HasIndex(c => c.PieceEmpreinte);
        builder.HasIndex(c => c.ConseillerId);
        // Un envoi rejoué avec la même clé ne crée pas un second client.
        builder.HasIndex(c => c.CleCreation).IsUnique().HasFilter("\"CleCreation\" IS NOT NULL");

        builder.HasIndex(c => c.NumeroClient).IsUnique();

        // Employe 0..1 -- conseiller de --> 0..* Client
        builder.HasOne(c => c.Conseiller)
            .WithMany(e => e.ClientsConseilles)
            .HasForeignKey(c => c.ConseillerId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
