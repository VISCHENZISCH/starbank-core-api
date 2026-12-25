using System.Security.Cryptography;
using System.Text;

namespace StarBank.Application.Audit;

/// <summary>
/// Empreinte d'un export du journal d'audit, calculée au fil de l'écriture : HMAC-SHA256 avec la clé de l'API
/// (<see cref="AuditOptions.CleEmpreinte"/>) pour tout nouvel export, SHA-256 simple pour vérifier les exports d'avant.
/// Forme canonique (indépendante de l'indentation XML) : chaque valeur est encodée
/// « longueur:valeur » (UTF-8) — aucune ambiguïté possible entre champs —, une ligne par bloc :
///   ExportAudit | Version | Depuis | Jusqua | Filtres | GenereLe | GenerePar
///   puis une ligne par entrée : Id | Horodatage | EmployeId | Login | Action | Ressource | AdresseIp | Resultat
///   puis le nombre d'entrées.
/// Les valeurs absentes (EmployeId, Login, Filtres) valent la chaîne vide.
/// Un export d'avant la version 2 n'a pas d'attribut Version : sa première ligne est « ExportAudit | Depuis | Jusqua » (et Filtres
/// s'il y en a), sans l'auteur ni la date de création. Retirer Version d'un export récent change donc l'empreinte.
/// Un export d'avant le classement par l'API n'a ni Libelle ni Sensible : sa ligne s'arrête à Resultat, ce qui garde
/// son empreinte identique et donc vérifiable. Un export récent ajoute Libelle puis Sensible (« true » ou « false »).
/// </summary>
public sealed class EmpreinteExport : IDisposable
{
    /// <summary>Exports d'avant la clé : n'importe qui peut recalculer l'empreinte, seul le journal en base fait foi.</summary>
    public const string AlgorithmeSha256 = "SHA-256";

    /// <summary>Exports actuels : l'empreinte ne se calcule qu'avec la clé de l'API.</summary>
    public const string AlgorithmeHmac = "HMAC-SHA256";

    /// <summary>Version écrite dans tout nouvel export : l'auteur et la date de création sont dans l'empreinte.</summary>
    public const string VersionActuelle = "2";

    /// <summary>Sans version : export d'avant la version 2, toujours vérifiable.</summary>
    public static bool VersionConnue(string? version) => version is null or VersionActuelle;

    private readonly IncrementalHash _hash;

    /// <param name="cle">Clé HMAC ; null pour l'empreinte SHA-256 des anciens exports.</param>
    public EmpreinteExport(byte[]? cle = null)
    {
        _hash = cle is null
            ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
            : IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, cle);
        Algorithme = cle is null ? AlgorithmeSha256 : AlgorithmeHmac;
    }

    public string Algorithme { get; }

    /// <summary>Préfixe de l'empreinte dans la ressource du journal d'audit (« sha256= » ou « hmac= »).</summary>
    public static string Marque(string algorithme) => algorithme == AlgorithmeHmac ? "hmac=" : "sha256=";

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

    /// <summary>
    /// En-tête d'avant la version 2 : « ExportAudit | Depuis | Jusqua », suivi de « | Filtres » pour un export filtré (un export complet garde
    /// exactement l'empreinte d'avant les filtres, et un filtre retiré du fichier fait échouer la vérification).
    /// </summary>
    public void AjouterEnTete(string depuis, string jusqua, string? filtres = null)
    {
        if (string.IsNullOrEmpty(filtres)) Ajouter("ExportAudit", depuis, jusqua);
        else Ajouter("ExportAudit", depuis, jusqua, filtres);
    }

    /// <summary>En-tête selon la version lue dans le fichier : tous les attributs en version 2, le format d'origine sans version.</summary>
    public void AjouterEnTete(string? version, string depuis, string jusqua, string? filtres, string genereLe, string generePar)
    {
        if (version is null) AjouterEnTete(depuis, jusqua, filtres);
        else Ajouter("ExportAudit", version, depuis, jusqua, filtres, genereLe, generePar);
    }

    public void AjouterEntree(string id, string horodatage, string? employeId, string? login,
        string action, string ressource, string adresseIp, string resultat, string? libelle = null, string? sensible = null)
    {
        if (libelle is null && sensible is null)
            Ajouter(id, horodatage, employeId, login, action, ressource, adresseIp, resultat);
        else
            Ajouter(id, horodatage, employeId, login, action, ressource, adresseIp, resultat, libelle, sensible);
    }

    public string Finaliser(int nombreEntrees)
    {
        Ajouter(nombreEntrees.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return Convert.ToHexStringLower(_hash.GetHashAndReset());
    }

    public void Dispose() => _hash.Dispose();
}
