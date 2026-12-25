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
        new("Employés", LiensRH.Employes, "employe"),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("Nouvel employé", LiensRH.NouvelEmploye, "nouveau-client"),
    ];

    public EntreeMenu? ActionPrincipale => new("Nouvel employé", LiensRH.NouvelEmploye, "plus");

    public IReadOnlyList<RubriqueAide> Aide =>
    [
        new("Combien de temps a un nouvel employé pour se connecter ?",
            "72 heures pour enregistrer son application d'authentification. Passé ce délai, un administrateur doit réinitialiser son second facteur."),
        new("Pourquoi ne puis-je pas créer un comptable ?",
            "Seul un administrateur crée un comptable ou un administrateur : la personne qui gère les comptes ne doit pas aussi pouvoir valider les opérations."),
        new("Un employé a oublié son mot de passe.",
            "Envoyez-lui un lien depuis sa fiche ; il choisira un nouveau mot de passe dans les 15 minutes, sur un poste de l'agence. Si son second facteur n'est pas encore enregistré, demandez à un administrateur."),
        new("Que se passe-t-il quand je désactive un employé ?",
            "Ses sessions sont fermées tout de suite. Son historique est conservé, et le compte peut être réactivé."),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterConfigurationPostes(configuration);
        services.AjouterClientApi<IEmployesApi, HttpEmployesApi, FakeEmployesApi>(configuration, "RH");
    }
}
