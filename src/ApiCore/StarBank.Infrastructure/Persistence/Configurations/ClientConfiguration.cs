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
        builder.Property(c => c.Email).HasMaxLength(255);
        builder.Property(c => c.Telephone).HasMaxLength(20);

        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TypePiece).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.PieceEmpreinte).HasMaxLength(64);
        builder.Property(c => c.PieceFin).HasMaxLength(4);
        builder.Property(c => c.NomRecherche).HasMaxLength(201).IsRequired();

        builder.HasIndex(c => c.NumeroClient).IsUnique();

        // Employe 0..1 -- conseiller de --> 0..* Client
        builder.HasOne(c => c.Conseiller)
            .WithMany(e => e.ClientsConseilles)
            .HasForeignKey(c => c.ConseillerId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
