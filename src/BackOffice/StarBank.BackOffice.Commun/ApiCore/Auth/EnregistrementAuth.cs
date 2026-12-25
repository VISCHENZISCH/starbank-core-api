using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace StarBank.BackOffice.Commun.ApiCore.Auth;

public static class EnregistrementAuth
{
    /// <summary>
    /// Connexion, second facteur, vérification du mot de passe, déconnexion, changement du mot de passe provisoire et choix par lien : un seul client, un seul drapeau
    /// (<c>ApiCore:Factices:Auth</c>), exposé sous six interfaces.
    /// </summary>
    public static IServiceCollection AjouterAuthApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterClientApi<IAuthApi, HttpAuthApi, FakeAuthApi>(configuration, "Auth");
        services.AddTransient(sp => (ISecondFacteurApi)sp.GetRequiredService<IAuthApi>());
        services.AddTransient(sp => (IVerificationMotDePasseApi)sp.GetRequiredService<IAuthApi>());
        services.AddTransient(sp => (IDeconnexionApi)sp.GetRequiredService<IAuthApi>());
        services.AddTransient(sp => (IChangementMotDePasseApi)sp.GetRequiredService<IAuthApi>());
        services.AddTransient(sp => (IChoixMotDePasseApi)sp.GetRequiredService<IAuthApi>());
        return services;
    }
}
