using System.Security.Cryptography;
using StarBank.Domain.Common;

namespace StarBank.Application.Common;

/// <summary>Génère les identifiants métier lisibles (numéros de client, de compte, références).</summary>
internal static class Generateur
{
    public static string Chiffres(int longueur) =>
        string.Concat(Enumerable.Range(0, longueur).Select(_ => RandomNumberGenerator.GetInt32(10)));

    public static string NumeroClient() => $"CLI{Chiffres(9)}";
    public static string NumeroCompte() => $"SB{Chiffres(14)}";

    /// <summary>« TRX », le jour de l'agence puis 8 chiffres.</summary>
    public static string ReferenceTransaction(DateTime maintenantUtc) => $"TRX{Agence.Jour(maintenantUtc):yyyyMMdd}{Chiffres(8)}";
}
