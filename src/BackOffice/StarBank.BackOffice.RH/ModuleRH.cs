using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.RH;

/// <summary>Module Ressources humaines : coquille, aucun écran dans cette livraison.</summary>
public sealed class ModuleRH : IModuleBackOffice
{
    public string Nom => "RH";
    public string Libelle => "Ressources humaines";
    public string PolicyRequise => NomsPolicies.RH;
    public int Ordre => 40;
    public string UrlAccueil => "/AVenir?ecran=Module Ressources humaines";
    public IReadOnlyList<EntreeMenu> Menu => [];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration) { }
}
