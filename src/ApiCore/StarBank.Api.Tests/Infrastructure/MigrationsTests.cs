using Microsoft.EntityFrameworkCore;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Tests.Infrastructure;

public class MigrationsTests
{
    /// <summary>Compare le modèle à la dernière migration, sans se connecter à une base.</summary>
    [Fact]
    public void Le_modele_n_a_pas_de_changement_sans_migration()
    {
        using var db = new StarBankDbContext(new DbContextOptionsBuilder<StarBankDbContext>().UseNpgsql("Host=inutilise").Options);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
