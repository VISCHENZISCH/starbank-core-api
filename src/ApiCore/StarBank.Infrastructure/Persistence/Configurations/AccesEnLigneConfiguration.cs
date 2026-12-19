using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class AccesEnLigneConfiguration : IEntityTypeConfiguration<AccesEnLigne>
{
    public void Configure(EntityTypeBuilder<AccesEnLigne> builder)
    {
        builder.ToTable("AccesEnLigne");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Etat).HasConversion<string>().HasMaxLength(10);
        builder.Property(a => a.CodeEmpreinte).HasMaxLength(64);

        // Au plus un accès par client.
        builder.HasIndex(a => a.ClientId).IsUnique();

        // Concurrence optimiste (xmin) : deux gels ou deux envois de code simultanés ne passent pas tous les deux (409).
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasOne(a => a.Client)
            .WithOne(c => c.Acces)
            .HasForeignKey<AccesEnLigne>(a => a.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
