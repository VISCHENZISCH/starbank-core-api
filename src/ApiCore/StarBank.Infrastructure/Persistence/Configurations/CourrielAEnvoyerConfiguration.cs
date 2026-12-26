using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class CourrielAEnvoyerConfiguration : IEntityTypeConfiguration<CourrielAEnvoyer>
{
    public void Configure(EntityTypeBuilder<CourrielAEnvoyer> builder)
    {
        // Un client ou un employé ; ni l'un ni l'autre pour un demandeur, qui n'a pas de fiche.
        builder.ToTable("Courriels", t => t.HasCheckConstraint("CK_Courriels_UnDestinataire",
            "num_nonnulls(\"ClientId\", \"EmployeId\") = CASE WHEN \"Type\" = 'RefusOuverture' THEN 0 ELSE 1 END"));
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
