using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Comptabilite;

/// <summary>Module Comptabilité : validation des opérations (principe des quatre yeux).</summary>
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
        new("Historique", "/AVenir?ecran=Historique", "horloge"),
        new("Rapprochements", "/AVenir?ecran=Rapprochements", "balance"),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("État du jour", "/AVenir?ecran=État du jour", "telecharger"),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration) { }
}
