using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace StarBank.Api.Securite;

/// <summary>Noms des claims du jeton et accès à l'employé connecté.</summary>
public static class Revendications
{
    public const string Login = "login";
    public const string Role = "role";
    public const string Matricule = "matricule";
    public const string VersionJeton = "ver";
    public const string Etape = "etape";

    /// <summary>Ajoutée à chaque requête (depuis la base) quand l'employé doit changer son mot de passe.</summary>
    public const string MotDePasseProvisoire = "mdp_provisoire";

    public static Guid EmployeId(this ClaimsPrincipal utilisateur) =>
        Guid.Parse(utilisateur.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? throw new InvalidOperationException("Jeton sans identifiant d'employé."));
}
