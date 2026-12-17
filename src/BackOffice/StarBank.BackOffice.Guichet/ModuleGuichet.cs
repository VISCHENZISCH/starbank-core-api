using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Guichet;

/// <summary>Module Guichet : coquille, aucun écran dans cette livraison.</summary>
public sealed class ModuleGuichet : IModuleBackOffice
{
    public string Nom => "Guichet";
    public string Libelle => "Guichet";
    public string PolicyRequise => NomsPolicies.Guichet;
    public int Ordre => 10;
    public string UrlAccueil => "/AVenir?ecran=Module Guichet";
    public IReadOnlyList<EntreeMenu> Menu => [];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration) { }
}
