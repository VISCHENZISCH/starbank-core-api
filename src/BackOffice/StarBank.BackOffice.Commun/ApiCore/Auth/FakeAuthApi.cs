using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Commun.ApiCore.Auth;

/// <summary>
/// Données de démonstration. Aucun secret dans le code : le mot de passe et le code
/// acceptés viennent de la configuration (user-secrets en développement).
/// Sans valeur configurée, toute tentative est refusée.
/// </summary>
public sealed class DemoOptions
{
    public const string Section = "ApiCore:Demo";
    public string? MotDePasse { get; set; }
    public string? CodeSecondFacteur { get; set; }

    /// <summary>État simulé par le tableau de bord factice : « donnees » (défaut), « vide » ou « erreur ».</summary>
    public string? EtatTableauDeBord { get; set; }

    /// <summary>« erreur » : le portefeuille de clients factice simule une panne de l'API.</summary>
    public string? EtatClients { get; set; }

    internal static bool Egal(string? attendu, string saisi) =>
        !string.IsNullOrEmpty(attendu) &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(attendu), Encoding.UTF8.GetBytes(saisi));
}

public sealed class FakeAuthApi(IOptions<DemoOptions> demo) : IAuthApi, ISecondFacteurApi, IVerificationMotDePasseApi, IDeconnexionApi, IChangementMotDePasseApi, IChoixMotDePasseApi
{
    /// <summary>Employés de démonstration.</summary>
    public static readonly IReadOnlyList<EmployeApi> Employes =
    [
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000002"), Matricule = "CNS-002", Nom = "A. Hounkpè", Login = "conseiller.02", Role = RolesApi.Conseiller, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000101"), Matricule = "CPT-001", Nom = "M. Kpossou", Login = "compta.01", Role = RolesApi.Comptable, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000201"), Matricule = "GCH-001", Nom = "S. Adjovi", Login = "guichet.01", Role = RolesApi.Guichetier, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000301"), Matricule = "RH-001", Nom = "F. Dossa", Login = "rh.01", Role = RolesApi.RH, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000401"), Matricule = "ADM-001", Nom = "Administrateur", Login = "admin", Role = RolesApi.Administrateur, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000501"), Matricule = "CNS-009", Nom = "B. Nouveau", Login = "conseiller.09", Role = RolesApi.Conseiller, Actif = true, DoitChangerMotDePasse = true },
    ];

    private const string PrefixeDefi = "defi-factice:";
    private const string PrefixeProvisoire = "jeton-factice-provisoire-";

    /// <summary>Démonstration : toujours l'étape Code (jamais d'enrôlement).</summary>
    public Task<Defi?> ConnexionAsync(string login, string motDePasse, CancellationToken ct)
    {
        var employe = Employes.FirstOrDefault(e => string.Equals(e.Login, login, StringComparison.OrdinalIgnoreCase));
        var ok = DemoOptions.Egal(demo.Value.MotDePasse, motDePasse);
        if (employe is null || !ok) return Task.FromResult<Defi?>(null);
        return Task.FromResult<Defi?>(new Defi
        {
            Jeton = PrefixeDefi + employe.Id,
            Expiration = DateTime.UtcNow.AddMinutes(5),
            Etape = EtapesConnexion.Code,
            Employe = employe
        });
    }

    public Task<Authentification?> VerifierCodeAsync(string jetonDefi, string code, CancellationToken ct)
    {
        var employe = jetonDefi.StartsWith(PrefixeDefi, StringComparison.Ordinal) && Guid.TryParse(jetonDefi[PrefixeDefi.Length..], out var id)
            ? Employes.FirstOrDefault(e => e.Id == id)
            : null;
        if (employe is null || !DemoOptions.Egal(demo.Value.CodeSecondFacteur, code))
            return Task.FromResult<Authentification?>(null);
        return Task.FromResult<Authentification?>(new Authentification
        {
            Jeton = (employe.DoitChangerMotDePasse ? PrefixeProvisoire : "jeton-factice-") + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            Expiration = DateTime.UtcNow.AddHours(8),
            Employe = employe
        });
    }

    /// <summary>Le mot de passe de démonstration (ApiCore:Demo:MotDePasse) est celui de tous les employés.</summary>
    public Task<bool> VerifierAsync(Guid employeId, string motDePasse, CancellationToken ct) =>
        Task.FromResult(DemoOptions.Egal(demo.Value.MotDePasse, motDePasse));

    /// <summary>Démonstration : aucune session à fermer côté API.</summary>
    public Task DeconnecterAsync(CancellationToken ct) => Task.CompletedTask;

    /// <summary>
    /// Démonstration : le mot de passe actuel est celui de ApiCore:Demo:MotDePasse ; le nouveau suit les règles de l'API.
    /// Les employés factices restent provisoires (liste statique partagée) : rien n'est mémorisé.
    /// </summary>
    public Task<ResultatChangementMotDePasse> ChangerAsync(string jeton, string ancienMotDePasse, string nouveauMotDePasse, CancellationToken ct)
    {
        if (!jeton.StartsWith(PrefixeProvisoire, StringComparison.Ordinal)) return Task.FromResult(ResultatChangementMotDePasse.SessionExpiree);
        if (!DemoOptions.Egal(demo.Value.MotDePasse, ancienMotDePasse)) return Task.FromResult(ResultatChangementMotDePasse.AncienIncorrect);
        if (nouveauMotDePasse == ancienMotDePasse)
            throw new ApiCoreException(System.Net.HttpStatusCode.UnprocessableEntity, "L'API Core a répondu 422.",
                probleme: new ProblemeApi("Règle métier non respectée", "Le nouveau mot de passe doit être différent de l'ancien.", new Dictionary<string, string>()));
        return Task.FromResult(ResultatChangementMotDePasse.Change);
    }

    /// <summary>Le seul lien valable en démonstration : /ChoisirMotDePasse#(cette valeur).</summary>
    public const string LienDemonstration = "lien-de-demonstration-starbank-2026-xxxxxxx";

    public Task<bool> ChoisirAsync(string jeton, string nouveauMotDePasse, CancellationToken ct) =>
        Task.FromResult(jeton == LienDemonstration);

    public Task FermerSessionAsync(string jeton, CancellationToken ct) => Task.CompletedTask;
}
