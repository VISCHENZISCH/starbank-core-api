using System.Security.Cryptography;
using System.Text.RegularExpressions;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;

namespace StarBank.BackOffice.RH.Employes;

public enum EtapeNouvelEmploye { Saisie = 1, Verification = 2, Confirmation = 3 }

public sealed record RoleVue(string Code, string Libelle, string Description, string Prefixe, bool Choisi);

/// <summary>Valeurs du formulaire, telles que saisies.</summary>
public sealed record SaisieEmploye(string? Nom, string? Matricule, string? Login, string? Role, string? Email = null, string? Mode = null);

public sealed record ValidationEmploye(DemandeEmploye? Demande, IReadOnlyDictionary<string, string> Erreurs);

/// <summary>Écran « Nouvel employé », déjà mis en forme.</summary>
public sealed partial class VueNouvelEmploye
{
    public const int NomMax = 100;
    public const int MatriculeMax = 20;
    public const int LoginMin = 3;
    public const int LoginMax = 50;
    public const int LongueurMotDePasse = 14;

    public required IReadOnlyList<RoleVue> Roles { get; init; }
    public required IReadOnlyList<ModeVue> Modes { get; init; }

    public static IReadOnlyList<EtapeVue> Etapes(EtapeNouvelEmploye courante) =>
        EtapeVue.Lister((int)courante, "Identité et rôle", "Vérification", "Compte créé");

    private static readonly (string Role, string Code, string Libelle, string Description, string Prefixe)[] Definitions =
    [
        (RolesApi.Guichetier, "guichet", "Guichet", "Caisse, dépôts et retraits d'espèces.", "GCH"),
        (RolesApi.Conseiller, "conseil", "Conseiller", "Portefeuille de clients, ouvertures de compte.", "CNS"),
        (RolesApi.Comptable, "comptabilite", "Comptabilité", "Validation des opérations, rapprochements.", "CPT"),
        (RolesApi.RH, "rh", "Ressources humaines", "Comptes des employés.", "RH"),
        (RolesApi.Administrateur, "admin", "Administration", "Tous les modules. Réservé aux administrateurs.", "ADM"),
    ];

    /// <summary>Rôles que seul un administrateur attribue (règle de l'API Core) : le comptable valide les opérations.</summary>
    public static readonly IReadOnlySet<string> RolesReservesAdministrateur = new HashSet<string> { RolesApi.Administrateur, RolesApi.Comptable };

    /// <summary>Rôles qu'un employé peut attribuer : l'administrateur seul attribue les rôles Administrateur et Comptable.</summary>
    public static IEnumerable<string> RolesPermis(bool administrateur) =>
        Definitions.Select(d => d.Role).Where(r => administrateur || !RolesReservesAdministrateur.Contains(r));

    public static string? LireRole(string? code, bool administrateur) =>
        Definitions.Where(d => d.Code == code && RolesPermis(administrateur).Contains(d.Role)).Select(d => d.Role).FirstOrDefault();

    public static string CodeRole(string role) => Definitions.First(d => d.Role == role).Code;
    public static string PrefixeRole(string role) => Definitions.First(d => d.Role == role).Prefixe;

    public static VueNouvelEmploye Depuis(SaisieEmploye s, bool administrateur)
    {
        var choisi = LireRole(s.Role, administrateur) ?? RolesApi.Guichetier;
        return new VueNouvelEmploye
        {
            Modes = ModesMotDePasse.Cartes(s.Mode),
            Roles = Definitions.Where(d => RolesPermis(administrateur).Contains(d.Role))
                .Select(d => new RoleVue(d.Code, d.Libelle, d.Description, d.Prefixe, d.Role == choisi)).ToList(),
        };
    }

    /// <summary>Rôles proposés pour remplacer <paramref name="actuel"/>, sans choix par défaut.</summary>
    public static IReadOnlyList<RoleVue> AutresRoles(string actuel, bool administrateur) =>
        Definitions.Where(d => d.Role != actuel && RolesPermis(administrateur).Contains(d.Role))
            .Select(d => new RoleVue(d.Code, d.Libelle, d.Description, d.Prefixe, false)).ToList();

    [GeneratedRegex("^[A-Z]{2,4}-[0-9]{3,6}$")]
    private static partial Regex MatriculeRegex();

    [GeneratedRegex("^[a-z][a-z0-9]*([._-][a-z0-9]+)*$")]
    private static partial Regex LoginRegex();

    public static ValidationEmploye Valider(SaisieEmploye s, bool administrateur, Guid cle, string motDePasse)
    {
        var e = new Dictionary<string, string>();

        var nom = string.IsNullOrWhiteSpace(s.Nom) ? "" : string.Join(' ', s.Nom.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (nom.Length == 0) e[nameof(SaisieEmploye.Nom)] = "Saisissez le nom de l'employé.";
        else if (nom.Length > NomMax || !nom.Any(char.IsLetter) || !nom.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '’' or '.'))
            e[nameof(SaisieEmploye.Nom)] = $"Le nom ne contient que des lettres, {NomMax} au plus.";

        var role = LireRole(s.Role, administrateur);
        if (role is null) e[nameof(SaisieEmploye.Role)] = "Choisissez le rôle de l'employé.";

        var matricule = s.Matricule?.Trim().ToUpperInvariant() ?? "";
        if (matricule.Length == 0 || matricule.Length > MatriculeMax || !MatriculeRegex().IsMatch(matricule))
            e[nameof(SaisieEmploye.Matricule)] = "Préfixe du métier et numéro, ex. CNS-010.";
        else if (role is not null && !matricule.StartsWith(PrefixeRole(role) + "-", StringComparison.Ordinal))
            e[nameof(SaisieEmploye.Matricule)] = $"Pour ce rôle, le matricule commence par {PrefixeRole(role)}-.";

        var login = s.Login?.Trim().ToLowerInvariant() ?? "";
        if (login.Length < LoginMin || login.Length > LoginMax || !LoginRegex().IsMatch(login))
            e[nameof(SaisieEmploye.Login)] = "Lettres minuscules, chiffres et points, ex. conseiller.10.";

        var email = string.IsNullOrWhiteSpace(s.Email) ? null : s.Email.Trim().ToLowerInvariant();
        var mode = ModesMotDePasse.Lire(s.Mode);
        if (mode is null) e[nameof(SaisieEmploye.Mode)] = "Choisissez comment l'employé reçoit son mot de passe.";
        if (email is not null && !AdresseCourriel.Valide(email)) e[nameof(SaisieEmploye.Email)] = AdresseCourriel.Erreur;
        else if (email is null && mode == ModeMotDePasse.Lien) e[nameof(SaisieEmploye.Email)] = "Saisissez l'adresse e-mail où envoyer le lien.";

        if (e.Count > 0) return new ValidationEmploye(null, e);
        return new ValidationEmploye(new DemandeEmploye(cle, matricule, nom, login, role!, mode == ModeMotDePasse.Provisoire ? motDePasse : null, email), e);
    }

    /// <summary>Lettres et chiffres sans ambiguïté (ni 0/O ni 1/l/I), groupés par quatre : « kT7m-Qp4r-Zx9w ».</summary>
    public static string MotDePasseProvisoire()
    {
        const string alphabet = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789";
        var groupes = Enumerable.Range(0, 3).Select(_ =>
            new string(Enumerable.Range(0, 4).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray()));
        return string.Join('-', groupes);
    }

    public static string LibelleRole(string role) => RolesApi.Libelle(role);
}
