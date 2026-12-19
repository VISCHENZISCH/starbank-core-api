using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;

namespace StarBank.BackOffice.RH;

/// <summary>Module Ressources humaines : comptes employés du back-office (liste, fiche, création, désactivation).</summary>
public sealed class ModuleRH : IModuleBackOffice
{
    public string Nom => "RH";
    public string Libelle => "Ressources humaines";
    public string PolicyRequise => NomsPolicies.RH;
    public int Ordre => 40;
    public string UrlAccueil => LiensRH.Employes;
    public string? UrlRecherche => LiensRH.Employes;

    public IReadOnlyList<EntreeMenu> Menu =>
    [
        new("Employés", LiensRH.Employes, "badge"),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("Nouvel employé", LiensRH.NouvelEmploye, "nouveau-client"),
    ];

    public EntreeMenu? ActionPrincipale => new("Nouvel employé", LiensRH.NouvelEmploye, "plus");

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterConfigurationPostes(configuration);
        services.AjouterClientApi<IEmployesApi, HttpEmployesApi, FakeEmployesApi>(configuration, "RH");
    }
}
