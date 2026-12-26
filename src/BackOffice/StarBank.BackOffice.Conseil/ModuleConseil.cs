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
    public const string CleOuvertures = "conseil:ouvertures";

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
        new("Demandes d'ouverture", LiensConseil.Ouvertures, "liste", CleOuvertures,
            n => n == 1 ? "1 demande d'ouverture à traiter" : $"{n} demandes d'ouverture à traiter"),
        new("Accès en ligne", LiensConseil.AccesEnLigne, "globe", CleAccesEnLigne,
            n => n == 1 ? "1 demande d'accès en ligne à traiter" : $"{n} demandes d'accès en ligne à traiter"),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("Nouveau client", LiensConseil.NouveauClient, "nouveau-client"),
        new("Ouvrir un compte", LiensConseil.OuvrirCompte, "carte"),
        new("Faire un virement", LiensConseil.Virement, "fleche"),
    ];

    public EntreeMenu? ActionPrincipale => new("Nouveau client", LiensConseil.NouveauClient, "plus");

    public IReadOnlyList<RubriqueAide> Aide =>
    [
        new("Je ne trouve pas un client.",
            "Vous ne voyez que les clients de votre portefeuille. Un client suivi par un autre conseiller n'apparaît ni dans la liste ni dans la recherche."),
        new("La création est refusée : le client existe déjà.",
            "Le téléphone, l'e-mail ou la pièce d'identité figure déjà dans un autre dossier. Ouvrez le dossier proposé, ou voyez avec son conseiller s'il n'est pas dans votre portefeuille."),
        new("Une personne a demandé un compte sur le site.",
            "Ouvrez « Demandes d'ouverture ». Vérifiez sa pièce d'identité, puis créez le client depuis la demande : il reçoit par e-mail son numéro de client et son code d'activation."),
        new("Le client n'arrive pas à activer son accès.",
            "Le code expire 48 heures après son envoi et ne sert qu'une fois. Envoyez-en un nouveau depuis sa fiche : l'ancien cesse de fonctionner."),
        new("Le virement est refusé alors que le numéro existe.",
            "Le nom doit être celui du titulaire du compte à créditer, avec tout son nom de famille ou toute sa raison sociale. Vérifiez les deux avec le client."),
        new("Le code d'accès en ligne ne part pas.",
            "Le client doit avoir une adresse e-mail. Après un changement d'adresse, aucun code n'est envoyé pendant 24 heures, pour que le client puisse réagir s'il n'en est pas l'auteur."),
        new("Le compte ouvert reste à zéro.",
            "Un dépôt initial en espèces est attendu au guichet. Le compte est crédité quand le client y verse la somme."),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterClientApi<IClientsApi, HttpClientsApi, FakeClientsApi>(configuration, "Clients");
        services.AjouterClientApi<IOuverturesApi, HttpOuverturesApi, FakeOuverturesApi>(configuration, "Clients");
    }

    /// <summary>Pastilles : demandes d'accès du portefeuille, et demandes d'ouverture communes à tous les conseillers.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CompteursAsync(IServiceProvider services, CancellationToken ct)
    {
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return new Dictionary<string, int>();
        var acces = services.GetRequiredService<IClientsApi>().DemandesAccesEnAttenteAsync(user.EmployeId(), ct);
        var ouvertures = services.GetRequiredService<IOuverturesApi>().CompterAsync(ct);
        await Task.WhenAll(acces, ouvertures);
        return new Dictionary<string, int> { [CleAccesEnLigne] = await acces, [CleOuvertures] = await ouvertures };
    }
}
