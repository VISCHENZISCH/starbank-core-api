using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.Application.Abstractions;
using StarBank.Application.Auth;
using StarBank.Application.Guichet;
using StarBank.Infrastructure.Persistence;
using StarBank.Infrastructure.Securite;

namespace StarBank.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("StarBank")
            ?? throw new InvalidOperationException("La chaîne de connexion 'StarBank' est manquante.");

        services.AddDbContext<StarBankDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(StarBankDbContext).Assembly.FullName)));

        services.AddScoped<IStarBankDbContext>(sp => sp.GetRequiredService<StarBankDbContext>());
        services.AddSingleton<IMotDePasseHasher, MotDePasseHasher>();

        services.AddOptions<SecondFacteurOptions>()
            .Bind(configuration.GetSection(SecondFacteurOptions.Section))
            .Validate(o => SecondFacteurOptions.CleValide(o.Cle), "SecondFacteur:Cle doit être une clé base64 de 32 octets exactement.")
            .ValidateOnStart();
        services.AddOptions<PiecesOptions>()
            .Bind(configuration.GetSection(PiecesOptions.Section))
            .Validate(o => PiecesOptions.CleValide(o.Cle), "Pieces:Cle doit être une clé base64 de 32 octets au moins.")
            .ValidateOnStart();
        services.AddSingleton<IEmpreintePiece, EmpreintePiece>();
        services.AddOptions<StarBank.Application.Audit.AuditOptions>()
            .Bind(configuration.GetSection(StarBank.Application.Audit.AuditOptions.Section))
            .Validate(o => StarBank.Application.Audit.AuditOptions.CleValide(o.CleEmpreinte),
                "Audit:CleEmpreinte doit être une clé base64 de 32 octets au moins.")
            .ValidateOnStart();
        services.AddOptions<GuichetOptions>().Bind(configuration.GetSection(GuichetOptions.Section));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ISecondFacteurService, SecondFacteurService>();
        services.AddSingleton<IEnvoiCourriel, EnvoiCourrielJournalise>();

        return services;
    }
}
