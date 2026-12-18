using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Application.Abstractions;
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

        return services;
    }
}
