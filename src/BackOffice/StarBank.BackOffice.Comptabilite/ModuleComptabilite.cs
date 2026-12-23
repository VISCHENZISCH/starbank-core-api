using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;

namespace StarBank.BackOffice.Comptabilite;

/// <summary>Module Comptabilité : validation des opérations (principe des quatre yeux), historique, état du jour, rapprochements.</summary>
public sealed class ModuleComptabilite : IModuleBackOffice
{
    public const string CleEnAttente = "comptabilite:en-attente";

    public string Nom => "Comptabilite";
    public string Libelle => "Comptabilité";
    public string PolicyRequise => NomsPolicies.Comptable;
    public int Ordre => 30;
    public string UrlAccueil => "/Comptabilite/TransactionsEnAttente";

    /// <summary>L'API Core n'a pas de route de rapprochement : l'écran n'existe qu'avec les données de démonstration.</summary>
    private bool _rapprochements;

    public IReadOnlyList<EntreeMenu> Menu =>
    [
        new("Transactions en attente", "/Comptabilite/TransactionsEnAttente", "liste", CleEnAttente,
            n => n == 1 ? "1 transaction attend une décision" : $"{n} transactions attendent une décision"),
        new("Historique", "/Comptabilite/Historique", "horloge"),
        .. _rapprochements ? [new EntreeMenu("Rapprochements", "/Comptabilite/Rapprochements", "balance")] : Array.Empty<EntreeMenu>(),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("État du jour", "/Comptabilite/EtatDuJour", "telecharger"),
    ];

    public IReadOnlyList<RubriqueAide> Aide =>
    [
        new("Pourquoi ne puis-je pas valider une transaction ?",
            "Celui qui a saisi une opération ne peut ni la valider ni la rejeter : un autre comptable doit décider. Si la transaction a déjà été traitée, rechargez la liste."),
        new("Quand l'argent bouge-t-il ?",
            "À la validation seulement. Une transaction en attente ou rejetée ne change aucun solde."),
        new("La validation est refusée alors que l'opération est correcte.",
            "Le compte a pu être bloqué, ou son solde a pu baisser depuis la saisie. La transaction reste en attente : corrigez la cause, ou rejetez-la avec un motif."),
        new("Où retrouver une décision passée ?",
            "Dans l'historique, sur 31 jours au plus à la fois. La recherche accepte la référence, le compte, le client ou l'identifiant d'un employé."),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterClientApi<ITransactionsEnAttenteApi, HttpTransactionsEnAttenteApi, FakeTransactionsEnAttenteApi>(configuration, "TransactionsEnAttente");
        _rapprochements = services.AjouterClientFacticeSeulement<IRapprochementsApi, FakeRapprochementsApi>(configuration, "Rapprochements");
        if (!_rapprochements) // sans route : 404. PostConfigure, car AddRazorPages remplace les conventions posées avant lui
            services.PostConfigure<RazorPagesOptions>(o => o.Conventions.AddAreaPageRouteModelConvention(Nom, "/Rapprochements", page => page.Selectors.Clear()));
    }

    /// <summary>Pastille « Transactions en attente ». Une panne de l'API n'empêche pas d'afficher le menu.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CompteursAsync(IServiceProvider services, CancellationToken ct)
    {
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return new Dictionary<string, int>();
        try
        {
            var liste = await services.GetRequiredService<ITransactionsEnAttenteApi>()
                .ListerAsync(new Validateur(user.EmployeId(), user.Login()), ct);
            return new Dictionary<string, int> { [CleEnAttente] = liste.Count };
        }
        catch (Exception e) when (e is ApiCoreException or InvalidOperationException)
        {
            return new Dictionary<string, int>();
        }
    }
}
