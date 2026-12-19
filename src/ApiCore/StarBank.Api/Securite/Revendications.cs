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

    /// <summary>Identifiant de la session du jeton (revendication sid) ; null pour un jeton sans session.</summary>
    public static Guid? SessionId(this ClaimsPrincipal utilisateur) =>
        Guid.TryParse(utilisateur.FindFirstValue(JwtRegisteredClaimNames.Sid), out var sid) ? sid : null;

    public static Guid EmployeId(this ClaimsPrincipal utilisateur) =>
        Guid.Parse(utilisateur.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? throw new InvalidOperationException("Jeton sans identifiant d'employé."));
}
