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
    /// Liaison directe avec l'API Core. Un pare-feu qui jette les paquets ne répond rien : sans délai de connexion court, chaque
    /// appel d'une page attendrait tout ApiCore:DelaiSecondes. Pas de redirection suivie : le jeton n'irait pas ailleurs, et un POST
    /// redirigé deviendrait un GET. Pas de cookies partagés entre employés ni de proxy pris dans l'environnement.
    /// </summary>
    public static SocketsHttpHandler Liaison() => new()
    {
        ConnectTimeout = TimeSpan.FromSeconds(4),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
    };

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
            .ConfigurePrimaryHttpMessageHandler(Liaison)
            .AddHttpMessageHandler<AdressePosteHandler>()
            .AddHttpMessageHandler<JetonApiHandler>();
        return services;
    }

    /// <summary>
    /// Client sans endpoint dans l'API Core : seule l'implémentation factice existe.
    /// Sans activation explicite, rien n'est enregistré et le module retire l'écran : aucune donnée de
    /// démonstration ne s'affiche par accident, et le reste du back-office démarre.
    /// </summary>
    /// <returns>Vrai si l'écran est disponible.</returns>
    public static bool AjouterClientFacticeSeulement<TInterface, TFactice>(
        this IServiceCollection services, IConfiguration configuration, string nom)
        where TInterface : class
        where TFactice : class, TInterface
    {
        if (!Lire(configuration).EstFactice(nom)) return false;
        services.AddSingleton<TInterface, TFactice>();
        return true;
    }
}
