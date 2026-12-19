namespace StarBank.Application.Auth;

/// <summary>Longueur des mots de passe d'employés, appliquée à la création, à la réinitialisation et au changement.</summary>
public static class PolitiqueMotDePasse
{
    public const int LongueurMin = 12;
    public const int LongueurMax = 128;
}
