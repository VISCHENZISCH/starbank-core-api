using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;

namespace StarBank.BackOffice.Conseil;

/// <summary>Module Conseiller : portefeuille, fiches client, nouveaux clients, comptes, accès en ligne.</summary>
public sealed class ModuleConseil : IModuleBackOffice
{
    public const string CleAccesEnLigne = "conseil:acces-en-ligne";

    public string Nom => "Conseil";
    public string Libelle => "Conseiller";
    public string PolicyRequise => NomsPolicies.Conseiller;
    public int Ordre => 20;
    public string UrlAccueil => "/Conseil/Clients";
    public string? UrlRecherche => "/Conseil/Clients";

    public IReadOnlyList<EntreeMenu> Menu =>
    [
        new("Mes clients", LiensConseil.MesClients, "clients"),
        new("Comptes", LiensConseil.Comptes, "comptes"),
        new("Accès en ligne", LiensConseil.AccesEnLigne, "globe", CleAccesEnLigne),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("Nouveau client", LiensConseil.NouveauClient, "nouveau-client"),
        new("Ouvrir un compte", LiensConseil.OuvrirCompte, "carte"),
    ];

    public EntreeMenu? ActionPrincipale => new("Nouveau client", LiensConseil.NouveauClient, "plus");

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterClientApi<IClientsApi, HttpClientsApi, FakeClientsApi>(configuration, "Clients");
    }

    /// <summary>Pastille « Accès en ligne » : demandes en attente dans le portefeuille du conseiller.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CompteursAsync(IServiceProvider services, CancellationToken ct)
    {
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return new Dictionary<string, int>();
        var n = await services.GetRequiredService<IClientsApi>().DemandesAccesEnAttenteAsync(user.EmployeId(), ct);
        return new Dictionary<string, int> { [CleAccesEnLigne] = n };
    }
}
