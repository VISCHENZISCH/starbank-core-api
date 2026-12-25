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
        builder.HasIndex(e => e.CleCreation).IsUnique();

        builder.Property(e => e.Email).HasMaxLength(255);

        // Jeton de concurrence : le même lien envoyé deux fois au même instant ne sert qu'une fois.
        builder.Property(e => e.LienEmpreinte).HasMaxLength(64).IsConcurrencyToken();
        builder.HasIndex(e => e.LienEmpreinte).IsUnique();

        builder.Property(e => e.DerniereAdresseIp).HasMaxLength(45);
        builder.Property(e => e.CreeLe).HasDefaultValueSql("now()");
        builder.Property(e => e.SecondFacteurSecret).HasMaxLength(128);

        // Second facteur : deux requêtes simultanées (même code rejoué, codes faux en rafale, enrôlement pendant
        // une confirmation) ne doivent jamais écrire toutes les deux. Jetons de concurrence, sans effet sur le schéma.
        builder.Property(e => e.SecondFacteurSecret).IsConcurrencyToken();
        builder.Property(e => e.SecondFacteurActif).IsConcurrencyToken();
        builder.Property(e => e.SecondFacteurDernierPas).IsConcurrencyToken();
        builder.Property(e => e.EchecsSecondFacteur).IsConcurrencyToken();

        // Même raison pour le mot de passe : de plusieurs essais simultanés, un seul est compté et vérifié.
        builder.Property(e => e.EchecsMotDePasse).IsConcurrencyToken();
    }
}
