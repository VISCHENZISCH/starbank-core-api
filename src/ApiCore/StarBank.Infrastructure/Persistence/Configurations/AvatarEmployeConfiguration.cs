using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class AvatarEmployeConfiguration : IEntityTypeConfiguration<AvatarEmploye>
{
    public void Configure(EntityTypeBuilder<AvatarEmploye> builder)
    {
        builder.ToTable("Avatars");
        builder.HasKey(a => a.EmployeId);
        builder.Property(a => a.EmployeId).ValueGeneratedNever();
        builder.Property(a => a.Dessin).HasMaxLength(40);
        builder.Property(a => a.TypePhoto).HasMaxLength(20);

        builder.HasOne(a => a.Employe)
            .WithOne()
            .HasForeignKey<AvatarEmploye>(a => a.EmployeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
