using System.Security.Cryptography;

namespace StarBank.Application.Common;

/// <summary>Génère les identifiants métier lisibles (numéros de client, de compte, références).</summary>
internal static class Generateur
{
    public static string Chiffres(int longueur) =>
        string.Concat(Enumerable.Range(0, longueur).Select(_ => RandomNumberGenerator.GetInt32(10)));

    public static string NumeroClient() => $"CLI{Chiffres(9)}";
    public static string NumeroCompte() => $"SB{Chiffres(14)}";
    public static string ReferenceTransaction() => $"TRX{DateTime.UtcNow:yyyyMMdd}{Chiffres(8)}";
}
