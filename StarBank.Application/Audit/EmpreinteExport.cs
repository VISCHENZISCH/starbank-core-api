using System.Security.Cryptography;
using System.Text;

namespace StarBank.Application.Audit;

/// <summary>
/// Empreinte SHA-256 d'un export du journal d'audit, calculée au fil de l'écriture.
/// Forme canonique (indépendante de l'indentation XML) : chaque valeur est encodée
/// « longueur:valeur » (UTF-8) — aucune ambiguïté possible entre champs —, une ligne par bloc :
///   ExportAudit | Depuis | Jusqua
///   puis une ligne par entrée : Id | Horodatage | EmployeId | Login | Action | Ressource | AdresseIp | Resultat
///   puis le nombre d'entrées.
/// Les valeurs absentes (EmployeId, Login) valent la chaîne vide.
/// </summary>
public sealed class EmpreinteExport : IDisposable
{
    public const string Algorithme = "SHA-256";
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public void Ajouter(params string?[] champs)
    {
        var ligne = new StringBuilder();
        foreach (var champ in champs)
        {
            var valeur = champ ?? string.Empty;
            ligne.Append(valeur.Length).Append(':').Append(valeur);
        }
        ligne.Append('\n');
        _hash.AppendData(Encoding.UTF8.GetBytes(ligne.ToString()));
    }

    public void AjouterEnTete(string depuis, string jusqua) => Ajouter("ExportAudit", depuis, jusqua);

    public void AjouterEntree(string id, string horodatage, string? employeId, string? login,
        string action, string ressource, string adresseIp, string resultat) =>
        Ajouter(id, horodatage, employeId, login, action, ressource, adresseIp, resultat);

    public string Finaliser(int nombreEntrees)
    {
        Ajouter(nombreEntrees.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return Convert.ToHexStringLower(_hash.GetHashAndReset());
    }

    public void Dispose() => _hash.Dispose();
}
