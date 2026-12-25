using Microsoft.Extensions.Diagnostics.HealthChecks;
using StarBank.BackOffice.Commun.Cache;

namespace StarBank.BackOffice.Cache;

public static class EnregistrementCache
{
    /// <summary>Redis si Redis:Adresse est renseignée, sinon la mémoire du programme.</summary>
    public static void AjouterCache(this WebApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection(RedisOptions.Section);
        var options = builder.Services.AddOptions<RedisOptions>().Bind(section)
            .Validate(o => o.Locale(), "Redis:Adresse doit être locale (127.0.0.1:6379) : la liaison n'est pas chiffrée.")
            .ValidateOnStart();
        if (builder.Environment.IsProduction())
            options.Validate(o => !o.Actif || o.MotDePasse.Length > 0, "Redis:MotDePasse est obligatoire en production.");

        builder.Services.AddMemoryCache();
        builder.Services.AddSingleton<MagasinMemoire>();
        builder.Services.AddSingleton<CachePartage>();
        if ((section.Get<RedisOptions>() ?? new()).Actif)
        {
            builder.Services.AddSingleton<MagasinRedis>();
            builder.Services.AddSingleton<IMagasinCache>(sp => sp.GetRequiredService<MagasinRedis>());
        }
        else
        {
            builder.Services.AddSingleton<IMagasinCache>(sp => sp.GetRequiredService<MagasinMemoire>());
        }
    }
}

/// <summary>Sonde /health/redis : saine seulement si Redis est réglé et répond.</summary>
public sealed class SanteRedis(IServiceProvider services) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        services.GetService<MagasinRedis>() is { } redis && await redis.RepondAsync()
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "Redis non réglé ou injoignable : le cache est dans la mémoire du back-office.");
}
