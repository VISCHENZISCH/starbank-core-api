using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration;

/// <summary>Module Administration : tableau de bord, journal d'audit, connexions, portefeuilles des conseillers, sessions ouvertes (fermeture), postes autorisés et paramètres (lecture seule).</summary>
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
        new("Connexions", LiensAdministration.Connexions, "cle"),
        new("Portefeuilles", LiensAdministration.Portefeuilles, "clients"),
        new("Postes autorisés", LiensAdministration.Postes, "ecran"),
        new("Paramètres", LiensAdministration.Parametres, "reglages"),
    ];

    public IReadOnlyList<RubriqueAide> Aide =>
    [
        new("Un employé a perdu son téléphone.",
            "Ouvrez sa fiche dans Ressources humaines et réinitialisez son second facteur. Ses sessions sont fermées et il a 72 heures pour enregistrer un nouvel appareil."),
        new("Un conseiller s'en va : que deviennent ses clients ?",
            "Ouvrez Portefeuilles et donnez-les à un autre conseiller. Tant que ce n'est pas fait, aucun conseiller ne les voit."),
        new("Comment couper une session suspecte ?",
            "Fermez-la depuis la liste des sessions ouvertes du tableau de bord. Pour bloquer la personne, désactivez son compte."),
        new("Que montre l'écran Connexions ?",
            "Les connexions réussies et refusées par jour sur sept jours, et les identifiants les plus refusés. Beaucoup de refus sur un même compte : appelez l'employé avant de réinitialiser quoi que ce soit."),
        new("Un export du journal d'audit est-il authentique ?",
            "Déposez le fichier dans la vérification d'export du journal. Une seule ligne modifiée suffit à le faire refuser."),
        new("Pourquoi les paramètres ne sont-ils pas modifiables ici ?",
            "Ils viennent de la configuration du serveur. L'écran sert à les contrôler et signale tout écart entre le back-office et l'API."),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterConfigurationPostes(configuration);
        services.AjouterClientApi<IAdministrationApi, HttpAdministrationApi, FakeAdministrationApi>(configuration, "Administration");
        services.AjouterClientApi<IPortefeuillesApi, HttpPortefeuillesApi, FakePortefeuillesApi>(configuration, "Administration");
    }
}
