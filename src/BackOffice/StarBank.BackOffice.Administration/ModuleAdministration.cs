using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration;

/// <summary>Module Administration : tableau de bord, journal d'audit, sessions ouvertes (fermeture), postes autorisés et paramètres (lecture seule).</summary>
public sealed class ModuleAdministration : IModuleBackOffice
{
    public string Nom => "Administration";
    public string Libelle => "Administration";
    public string PolicyRequise => NomsPolicies.Admin;
    public int Ordre => 50;
    public string UrlAccueil => LiensAdministration.TableauDeBord;

    public IReadOnlyList<EntreeMenu> Menu =>
    [
        new("Tableau de bord", LiensAdministration.TableauDeBord, "accueil"),
        new("Journal d'audit", LiensAdministration.Journal, "bouclier"),
        new("Postes autorisés", LiensAdministration.Postes, "ecran"),
        new("Paramètres", LiensAdministration.Parametres, "reglages"),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterConfigurationPostes(configuration);
        services.AjouterClientApi<IAdministrationApi, HttpAdministrationApi, FakeAdministrationApi>(configuration, "Administration");
    }
}
