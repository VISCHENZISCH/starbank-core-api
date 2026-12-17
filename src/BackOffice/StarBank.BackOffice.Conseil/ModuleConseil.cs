using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Conseil;

/// <summary>Module Conseiller : portefeuille, fiches client, ouverture de compte.</summary>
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
        new("Mes clients", "/Conseil/Clients", "clients"),
        new("Comptes", "/AVenir?ecran=Comptes", "comptes"),
        new("Accès en ligne", "/AVenir?ecran=Accès en ligne", "globe", CleAccesEnLigne),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("Nouveau client", "/AVenir?ecran=Nouveau client", "nouveau-client"),
        new("Ouvrir un compte", "/Conseil/Clients/OuvrirCompte", "carte"),
    ];

    public EntreeMenu? ActionPrincipale => new("Nouveau client", "/AVenir?ecran=Nouveau client", "plus");

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration) { }
}
