using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace StarBank.BackOffice.Commun.ApiCore;

public static class EnregistrementClients
{
    private static ApiCoreOptions Lire(IConfiguration configuration) =>
        configuration.GetSection(ApiCoreOptions.Section).Get<ApiCoreOptions>() ?? new ApiCoreOptions();

    /// <summary>
    /// Client dont l'API Core expose déjà les routes : implémentation HTTP par défaut,
    /// implémentation factice si ApiCore:Factices:{nom} = true.
    /// </summary>
    public static IServiceCollection AjouterClientApi<TInterface, THttp, TFactice>(
        this IServiceCollection services, IConfiguration configuration, string nom)
        where TInterface : class
        where THttp : XmlApiClient, TInterface
        where TFactice : class, TInterface
    {
        if (Lire(configuration).EstFactice(nom))
        {
            services.AddSingleton<TInterface, TFactice>();
            return services;
        }

        services.TryAddTransient<AdressePosteHandler>();
        services.AddHttpClient<TInterface, THttp>((sp, http) =>
            {
                var options = sp.GetRequiredService<IOptions<ApiCoreOptions>>().Value;
                http.BaseAddress = options.BaseUrl
                    ?? throw new InvalidOperationException("ApiCore:BaseUrl est absent de la configuration.");
                http.Timeout = TimeSpan.FromSeconds(options.DelaiSecondes);
            })
            .AddHttpMessageHandler<AdressePosteHandler>()
            .AddHttpMessageHandler<JetonApiHandler>();
        return services;
    }

    /// <summary>
    /// Client sans endpoint dans l'API Core : seule l'implémentation factice existe.
    /// Le démarrage échoue si elle n'est pas activée explicitement, pour qu'aucun écran
    /// n'affiche des données de démonstration par accident.
    /// </summary>
    public static IServiceCollection AjouterClientFacticeSeulement<TInterface, TFactice>(
        this IServiceCollection services, IConfiguration configuration, string nom)
        where TInterface : class
        where TFactice : class, TInterface
    {
        if (!Lire(configuration).EstFactice(nom))
            throw new InvalidOperationException(
                $"{typeof(TInterface).Name} : l'API Core n'expose pas encore les routes nécessaires. " +
                $"Activez ApiCore:Factices:{nom} = true pour utiliser les données de démonstration.");
        services.AddSingleton<TInterface, TFactice>();
        return services;
    }
}
