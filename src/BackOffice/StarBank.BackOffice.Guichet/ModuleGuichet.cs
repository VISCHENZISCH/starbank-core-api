using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;

namespace StarBank.BackOffice.Guichet;

/// <summary>Module Guichet : caisse du jour, recherche d'un compte, dépôt et retrait d'espèces, journal du jour.</summary>
public sealed class ModuleGuichet : IModuleBackOffice
{
    public const string CleEnAttente = "guichet:en-attente";

    public string Nom => "Guichet";
    public string Libelle => "Guichet";
    public string PolicyRequise => NomsPolicies.Guichet;
    public int Ordre => 10;
    public string UrlAccueil => LiensGuichet.Caisse;

    public IReadOnlyList<EntreeMenu> Menu =>
    [
        new("Caisse du jour", LiensGuichet.Caisse, "especes"),
        new("Comptes", LiensGuichet.Comptes, "comptes"),
        new("Journal du jour", LiensGuichet.Journal, "horloge", CleEnAttente),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("Dépôt d'espèces", LiensGuichet.NouvelleOperation(SensGuichet.Depot), "credit"),
        new("Retrait d'espèces", LiensGuichet.NouvelleOperation(SensGuichet.Retrait), "debit"),
    ];

    public void EnregistrerServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AjouterClientApi<IGuichetApi, HttpGuichetApi, FakeGuichetApi>(configuration, "Guichet");

        // Règles que l'écran du guichet applique lui-même : l'écran Paramètres de l'Administration les compare à l'API Core.
        static string V(decimal m) => m.ToString(CultureInfo.InvariantCulture);
        services.DeclarerReglage(new("Guichet", "Guichet:SeuilValidation", "Seuil de validation (écran du guichet)", V(ReglesGuichet.SeuilValidation),
            "Seuil au-delà duquel l'écran du guichet annonce une validation de la comptabilité et exige un motif.", SourceParametre.Code));
        services.DeclarerReglage(new("Guichet", "Guichet:MontantMinimum", "Montant minimum (écran du guichet)", V(ReglesGuichet.MontantMinimum),
            "En dessous, l'écran du guichet refuse le dépôt ou le retrait.", SourceParametre.Code));
        services.DeclarerReglage(new("Guichet", "Guichet:MontantMaximum", "Montant maximum (écran du guichet)", V(ReglesGuichet.MontantMaximum),
            "Au-delà, l'écran du guichet renvoie vers un virement.", SourceParametre.Code));
        services.DeclarerReglage(new("Guichet", "Guichet:FondsMaximum", "Fonds maximum (écran du guichet)", V(ReglesGuichet.FondsMaximum),
            "Plafond des fonds d'ouverture que l'écran de la caisse accepte.", SourceParametre.Code));
    }

    /// <summary>Pastille « Journal du jour » : opérations du guichetier en attente de validation. Une panne n'empêche pas le menu.</summary>
    public async Task<IReadOnlyDictionary<string, int>> CompteursAsync(IServiceProvider services, CancellationToken ct)
    {
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return new Dictionary<string, int>();
        try
        {
            var caisse = await services.GetRequiredService<IGuichetApi>().LireCaisseAsync(new Guichetier(user.EmployeId(), user.Login()), ct);
            return new Dictionary<string, int> { [CleEnAttente] = caisse.Operations.Count(o => o.Statut == StatutOperationGuichet.EnAttente) };
        }
        catch (ApiCoreException)
        {
            return new Dictionary<string, int>();
        }
    }
}
