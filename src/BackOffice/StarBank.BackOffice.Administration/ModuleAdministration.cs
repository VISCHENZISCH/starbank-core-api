using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration;

/// <summary>Module Administration : coquille, aucun écran dans cette livraison.</summary>
public sealed class ModuleAdministration : IModuleBackOffice
{
    public string Nom => "Administration";
    public string Libelle => "Administration";
    public string PolicyRequise => NomsPolicies.Admin;
    public int Ordre => 50;
    public string UrlAccueil => "/AVenir?ecran=Module Administration";
    public IReadOnlyList<EntreeMenu> Menu => [];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration) { }
}
