using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Persistence.Configurations;

public class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("Transactions");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Reference).HasMaxLength(30).IsRequired();
        builder.Property(t => t.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Libelle).HasMaxLength(255);
        builder.Property(t => t.Statut).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.MotifRejet).HasMaxLength(500);

        builder.HasIndex(t => t.Reference).IsUnique();
        builder.HasIndex(t => t.DateOperation);

        // Restrict partout : un historique bancaire ne doit jamais être supprimé en cascade
        // (et SQL Server refuse plusieurs chemins de cascade vers la même table).
        builder.HasOne(t => t.CompteSource)
            .WithMany(c => c.TransactionsSortantes)
            .HasForeignKey(t => t.CompteSourceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.CompteDestination)
            .WithMany(c => c.TransactionsEntrantes)
            .HasForeignKey(t => t.CompteDestinationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.Employe)
            .WithMany(e => e.TransactionsInitiees)
            .HasForeignKey(t => t.EmployeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
