using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class EmployeConfiguration : IEntityTypeConfiguration<Employe>
{
    public void Configure(EntityTypeBuilder<Employe> builder)
    {
        builder.ToTable("Employes");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Matricule).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Nom).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Login).HasMaxLength(50).IsRequired();
        builder.Property(e => e.MotDePasseHash).HasMaxLength(255).IsRequired();
        builder.Property(e => e.Role).HasConversion<string>().HasMaxLength(20);

        builder.HasIndex(e => e.Matricule).IsUnique();
        builder.HasIndex(e => e.Login).IsUnique();
    }
}
