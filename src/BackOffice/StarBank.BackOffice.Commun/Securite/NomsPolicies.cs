using Microsoft.AspNetCore.Authorization;

namespace StarBank.BackOffice.Commun.Securite;

/// <summary>Une policy par rôle métier du back-office.</summary>
public static class NomsPolicies
{
    public const string Guichet = nameof(Guichet);
    public const string Conseiller = nameof(Conseiller);
    public const string Comptable = nameof(Comptable);
    public const string RH = nameof(RH);
    public const string Admin = nameof(Admin);

    public static readonly IReadOnlyList<string> Toutes = [Guichet, Conseiller, Comptable, RH, Admin];
}

/// <summary>Rôles tels que l'API Core les émet (enum StarBank.Domain.Enums.Role).</summary>
public static class RolesApi
{
    public const string Guichetier = nameof(Guichetier);
    public const string Conseiller = nameof(Conseiller);
    public const string Comptable = nameof(Comptable);
    public const string RH = nameof(RH);
    public const string Administrateur = nameof(Administrateur);

    /// <summary>Libellé affiché sous le nom de l'employé.</summary>
    public static string Libelle(string? role) => role switch
    {
        Guichetier => "Guichet",
        Conseiller => "Conseiller",
        Comptable => "Comptabilité",
        RH => "Ressources humaines",
        Administrateur => "Administration",
        _ => "Employé"
    };
}

public static class PoliciesBackOffice
{
    /// <summary>
    /// Enregistre les cinq policies. Comme dans l'API Core, l'administrateur satisfait toutes les policies.
    /// La policy de repli exige un employé authentifié : seules les pages [AllowAnonymous] y échappent.
    /// </summary>
    public static void Configurer(AuthorizationOptions options)
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();

        Ajouter(options, NomsPolicies.Guichet, RolesApi.Guichetier);
        Ajouter(options, NomsPolicies.Conseiller, RolesApi.Conseiller);
        Ajouter(options, NomsPolicies.Comptable, RolesApi.Comptable);
        Ajouter(options, NomsPolicies.RH, RolesApi.RH);
        Ajouter(options, NomsPolicies.Admin);
    }

    private static void Ajouter(AuthorizationOptions options, string nom, params string[] roles) =>
        options.AddPolicy(nom, p => p
            .RequireAuthenticatedUser()
            .RequireRole(roles.Append(RolesApi.Administrateur)));
}
