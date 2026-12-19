using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class JournalAuditConfiguration : IEntityTypeConfiguration<JournalAudit>
{
    public void Configure(EntityTypeBuilder<JournalAudit> builder)
    {
        builder.ToTable("JournauxAudit");
        builder.HasKey(j => j.Id);

        builder.Property(j => j.Action).HasMaxLength(100).IsRequired();
        builder.Property(j => j.Ressource).HasMaxLength(200).IsRequired();
        builder.Property(j => j.AdresseIp).HasMaxLength(45); // IPv6 max
        builder.Property(j => j.Resultat).HasMaxLength(50).IsRequired();
        builder.Property(j => j.Motif).HasMaxLength(500);
        builder.Property(j => j.Libelle).HasMaxLength(200).IsRequired();
        builder.Property(j => j.Recherche).HasMaxLength(700).IsRequired();

        builder.HasIndex(j => j.Horodatage);
        builder.HasIndex(j => j.ClientId);

        builder.HasOne(j => j.Employe)
            .WithMany(e => e.JournauxAudit)
            .HasForeignKey(j => j.EmployeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
