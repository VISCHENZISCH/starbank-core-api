using Microsoft.AspNetCore.Http;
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

    public IReadOnlyList<EntreeMenu> Menu =>
    [
        new("Transactions en attente", "/Comptabilite/TransactionsEnAttente", "liste", CleEnAttente),
        new("Historique", "/Comptabilite/Historique", "horloge"),
        new("Rapprochements", "/Comptabilite/Rapprochements", "balance"),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("État du jour", "/Comptabilite/EtatDuJour", "telecharger"),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterClientApi<ITransactionsEnAttenteApi, HttpTransactionsEnAttenteApi, FakeTransactionsEnAttenteApi>(configuration, "TransactionsEnAttente");
        services.AjouterClientFacticeSeulement<IRapprochementsApi, FakeRapprochementsApi>(configuration, "Rapprochements");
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
