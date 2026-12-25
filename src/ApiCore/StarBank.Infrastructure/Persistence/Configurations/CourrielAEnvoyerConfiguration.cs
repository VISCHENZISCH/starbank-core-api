using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class CourrielAEnvoyerConfiguration : IEntityTypeConfiguration<CourrielAEnvoyer>
{
    public void Configure(EntityTypeBuilder<CourrielAEnvoyer> builder)
    {
        builder.ToTable("Courriels", t => t.HasCheckConstraint("CK_Courriels_UnDestinataire", "num_nonnulls(\"ClientId\", \"EmployeId\") = 1"));
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(40);
        builder.Property(c => c.Statut).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Adresse).HasMaxLength(255);
        builder.Property(c => c.Cause).HasMaxLength(200);
        // Jeton de concurrence : deux envois simultanés du même e-mail → un seul réserve l'essai.
        builder.Property(c => c.Essais).IsConcurrencyToken();

        builder.HasIndex(c => c.ProchainEssaiLe).HasFilter("\"Statut\" = 'EnAttente'");

        builder.HasOne(c => c.Client)
            .WithMany()
            .HasForeignKey(c => c.ClientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Employe)
            .WithMany()
            .HasForeignKey(c => c.EmployeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
