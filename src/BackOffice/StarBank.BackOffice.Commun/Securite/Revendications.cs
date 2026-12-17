using System.Security.Claims;

namespace StarBank.BackOffice.Commun.Securite;

/// <summary>Revendications portées par le cookie du back-office.</summary>
public static class Revendications
{
    public const string NomComplet = "sb:nom";
    public const string Matricule = "sb:matricule";
    public const string Poste = "sb:poste";
    public const string NomJeton = "access_token";

    public static Guid EmployeId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    public static string Login(this ClaimsPrincipal user) => user.Identity?.Name ?? string.Empty;

    public static string NomAffiche(this ClaimsPrincipal user) => user.FindFirstValue(NomComplet) ?? user.Login();

    public static string? Role(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.Role);

    /// <summary>« Akpédjé Hounkpè » → « AH ».</summary>
    public static string Initiales(string nom)
    {
        var mots = nom.Split([' ', '-', '.'], StringSplitOptions.RemoveEmptyEntries);
        return mots.Length switch
        {
            0 => "?",
            1 => mots[0][..Math.Min(2, mots[0].Length)].ToUpperInvariant(),
            _ => string.Concat(char.ToUpperInvariant(mots[0][0]), char.ToUpperInvariant(mots[^1][0]))
        };
    }

    /// <summary>« Akpédjé Hounkpè » → « A. Hounkpè ».</summary>
    public static string NomCourt(string nom)
    {
        var mots = nom.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return mots.Length < 2 ? nom : $"{mots[0][0]}. {string.Join(' ', mots[1..])}";
    }
}
