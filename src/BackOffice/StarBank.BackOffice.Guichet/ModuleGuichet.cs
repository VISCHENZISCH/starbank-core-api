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
        new("Journal du jour", LiensGuichet.Journal, "horloge", CleEnAttente,
            n => n == 1 ? "1 de vos opérations attend la comptabilité" : $"{n} de vos opérations attendent la comptabilité"),
    ];

    public IReadOnlyList<EntreeMenu> Raccourcis =>
    [
        new("Dépôt d'espèces", LiensGuichet.NouvelleOperation(SensGuichet.Depot), "credit"),
        new("Retrait d'espèces", LiensGuichet.NouvelleOperation(SensGuichet.Retrait), "debit"),
    ];

    public IReadOnlyList<RubriqueAide> Aide =>
    [
        new("Pourquoi mon opération est-elle en attente ?",
            "Au-delà du seuil de validation, un comptable doit décider avant tout mouvement. Le seuil porte aussi sur le cumul du jour : plusieurs petits retraits sur le même compte peuvent le dépasser."),
        new("Le retrait est refusé pour pièce non conforme.",
            "Le type et le numéro doivent être ceux de la pièce enregistrée au dossier du client. Si la pièce a changé, le client doit d'abord voir son conseiller."),
        new("Ma connexion a coupé pendant une opération : dois-je la refaire ?",
            "Regardez d'abord le journal du jour. Si l'opération y figure, elle est enregistrée."),
        new("Puis-je rouvrir ma caisse après la clôture ?",
            "Non. La clôture est définitive pour la journée et l'écart constaté est figé. Une nouvelle caisse s'ouvre le lendemain."),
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
