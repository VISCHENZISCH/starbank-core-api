using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace StarBank.BackOffice.Commun.ApiCore.Auth;

public static class EnregistrementAuth
{
    /// <summary>
    /// Connexion, second facteur et vérification du mot de passe : un seul client, un seul drapeau
    /// (<c>ApiCore:Factices:Auth</c>), exposé sous les trois interfaces.
    /// </summary>
    public static IServiceCollection AjouterAuthApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterClientApi<IAuthApi, HttpAuthApi, FakeAuthApi>(configuration, "Auth");
        services.AddTransient(sp => (ISecondFacteurApi)sp.GetRequiredService<IAuthApi>());
        services.AddTransient(sp => (IVerificationMotDePasseApi)sp.GetRequiredService<IAuthApi>());
        return services;
    }
}
