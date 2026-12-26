using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class ControleSoldesConfiguration : IEntityTypeConfiguration<ControleSoldes>
{
    public void Configure(EntityTypeBuilder<ControleSoldes> builder)
    {
        builder.ToTable("ControlesSoldes");
        builder.HasKey(c => c.Jour);
    }
}
