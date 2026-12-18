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

public sealed class FakeAuthApi(IOptions<DemoOptions> demo) : IAuthApi
{
    /// <summary>Employés des maquettes (Tableau-de-bord : A. Hounkpè ; Action-sensible : M. Kpossou).</summary>
    public static readonly IReadOnlyList<EmployeApi> Employes =
    [
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000002"), Matricule = "CNS-002", Nom = "A. Hounkpè", Login = "conseiller.02", Role = RolesApi.Conseiller, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000101"), Matricule = "CPT-001", Nom = "M. Kpossou", Login = "compta.01", Role = RolesApi.Comptable, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000201"), Matricule = "GCH-001", Nom = "S. Adjovi", Login = "guichet.01", Role = RolesApi.Guichetier, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000301"), Matricule = "RH-001", Nom = "F. Dossa", Login = "rh.01", Role = RolesApi.RH, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000401"), Matricule = "ADM-001", Nom = "Administrateur", Login = "admin", Role = RolesApi.Administrateur, Actif = true },
        new() { Id = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000501"), Matricule = "CNS-009", Nom = "B. Nouveau", Login = "conseiller.09", Role = RolesApi.Conseiller, Actif = true, DoitChangerMotDePasse = true },
    ];

    public Task<Authentification?> ConnexionAsync(string login, string motDePasse, CancellationToken ct)
    {
        var employe = Employes.FirstOrDefault(e => string.Equals(e.Login, login, StringComparison.OrdinalIgnoreCase));
        var ok = DemoOptions.Egal(demo.Value.MotDePasse, motDePasse);
        if (employe is null || !ok) return Task.FromResult<Authentification?>(null);
        return Task.FromResult<Authentification?>(new Authentification
        {
            Jeton = "jeton-factice-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            Expiration = DateTime.UtcNow.AddHours(8),
            Employe = employe
        });
    }
}

public sealed class FakeSecondFacteurApi(IOptions<DemoOptions> demo) : ISecondFacteurApi
{
    public Task<bool> VerifierCodeAsync(Guid employeId, string code, CancellationToken ct) =>
        Task.FromResult(DemoOptions.Egal(demo.Value.CodeSecondFacteur, code));
}

/// <summary>Le mot de passe de démonstration (ApiCore:Demo:MotDePasse) est celui de tous les employés.</summary>
public sealed class FakeVerificationMotDePasseApi(IOptions<DemoOptions> demo) : IVerificationMotDePasseApi
{
    public Task<bool> VerifierAsync(Guid employeId, string motDePasse, CancellationToken ct) =>
        Task.FromResult(DemoOptions.Egal(demo.Value.MotDePasse, motDePasse));
}
