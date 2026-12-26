using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace StarBank.Api.Tests.Infrastructure;

/// <summary>
/// Test ignoré sans la variable STARBANK_TEST_POSTGRES (chaîne de connexion d'un serveur jetable). Elle n'est posée que
/// par GitHub Actions : rien n'est lancé sur un poste de développement.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactPostgresAttribute : FactAttribute
{
    public FactPostgresAttribute() => Skip = UsinePostgres.RaisonIgnore;
}

/// <summary>Comme <see cref="FactPostgresAttribute"/>, avec des données.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TheoryPostgresAttribute : TheoryAttribute
{
    public TheoryPostgresAttribute() => Skip = UsinePostgres.RaisonIgnore;
}

/// <summary>API de test sur un vrai PostgreSQL : une base neuve par usine, créée par les migrations et supprimée à la fin.</summary>
public sealed class UsinePostgres : UsineApi
{
    private const string Variable = "STARBANK_TEST_POSTGRES";

    internal static string? Serveur => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } v ? v : null;

    internal static string? RaisonIgnore => Serveur is null ? $"Demande PostgreSQL ({Variable}) : lancé par GitHub Actions." : null;

    private UsinePostgres() => Configuration["ConnectionStrings:StarBank"] =
        new NpgsqlConnectionStringBuilder(Serveur) { Database = "starbank_test_" + Guid.NewGuid().ToString("N") }.ConnectionString;

    /// <param name="portail">Connexion à db-portail, quand le test relie les deux bases.</param>
    public static async Task<UsinePostgres> CreerAsync(Action<IServiceCollection>? services = null, string? portail = null)
    {
        var usine = new UsinePostgres { ServicesSupplementaires = services };
        if (portail is not null) usine.Configuration["ConnectionStrings:Portail"] = portail;
        await usine.BaseAsync(async db => { await db.Database.MigrateAsync(); return 0; });
        return usine;
    }

    protected override void ConfigurerBase(IServiceCollection services) { }

    public override async ValueTask DisposeAsync()
    {
        await BaseAsync(db => db.Database.EnsureDeletedAsync());
        await base.DisposeAsync();
    }
}
