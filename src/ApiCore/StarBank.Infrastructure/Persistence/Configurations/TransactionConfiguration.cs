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
        // Jeton de concurrence : deux comptables qui décident en même temps → le second reçoit un 409.
        builder.Property(t => t.Statut).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
        builder.Property(t => t.MotifDecision).HasMaxLength(500);

        builder.Property(t => t.MotifSaisie).HasMaxLength(500);

        builder.HasIndex(t => t.Reference).IsUnique();
        // Un envoi rejoué avec la même clé ne crée pas une seconde opération.
        builder.HasIndex(t => t.CleIdempotence).IsUnique().HasFilter("\"CleIdempotence\" IS NOT NULL");
        builder.HasIndex(t => t.DateOperation);
        builder.HasIndex(t => t.DecideLe);
        builder.HasIndex(t => t.Statut);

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

        builder.HasOne(t => t.Caisse)
            .WithMany()
            .HasForeignKey(t => t.CaisseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.DecidePar)
            .WithMany()
            .HasForeignKey(t => t.DecideParId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
