using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class SessionEmployeConfiguration : IEntityTypeConfiguration<SessionEmploye>
{
    public void Configure(EntityTypeBuilder<SessionEmploye> builder)
    {
        builder.ToTable("Sessions");
        builder.HasKey(s => s.Id);

        // L'identifiant est celui du jeton (sid) : il n'est jamais généré par la base.
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.AdresseIp).HasMaxLength(45).IsRequired();
        builder.Property(s => s.Fermeture).HasConversion<string>().HasMaxLength(30);

        builder.HasIndex(s => s.EmployeId);
        builder.HasIndex(s => new { s.FermeeLe, s.ExpireLe });

        builder.HasOne(s => s.Employe)
            .WithMany()
            .HasForeignKey(s => s.EmployeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
