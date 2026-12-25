using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Export du journal et vérification de démonstration, au format de l'API Core : même XML, même empreinte SHA-256 canonique
/// (« longueur:valeur », une ligne par bloc), pour que la démonstration se comporte comme la vraie route.
/// L'empreinte n'est qu'un témoin de démonstration, sans valeur de sécurité.
/// </summary>
internal static class ExportFactice
{
    private const string VersionActuelle = "2";

    public static string Iso(DateTimeOffset d) => d.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);

    /// <summary>Le fichier XML d'export et son empreinte.</summary>
    public static (byte[] Contenu, string Empreinte) Produire(IReadOnlyList<EntreeAudit> entrees, DateTimeOffset debut, DateTimeOffset fin,
        DateTimeOffset genereLe, string generePar, Func<string?, Guid?> employeId, string? filtres = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AjouterEnTete(hash, VersionActuelle, Iso(debut), Iso(fin), filtres, Iso(genereLe), generePar);
        var racine = new XElement("ExportAudit",
            new XAttribute("Version", VersionActuelle), new XAttribute("Depuis", Iso(debut)), new XAttribute("Jusqua", Iso(fin)),
            string.IsNullOrEmpty(filtres) ? null : new XAttribute("Filtres", filtres),
            new XAttribute("GenereLe", Iso(genereLe)), new XAttribute("GenerePar", generePar));
        foreach (var e in entrees.OrderBy(e => e.Horodatage))
        {
            var id = employeId(e.Login)?.ToString();
            var sensible = e.Sensible ? "true" : "false";
            Ajouter(hash, e.Id.ToString(), Iso(e.Horodatage), id, e.Login, e.Action, e.Ressource, e.AdresseIp, e.Resultat, e.Libelle, sensible);
            racine.Add(new XElement("EntreeAudit",
                new XElement("Id", e.Id.ToString()), new XElement("Horodatage", Iso(e.Horodatage)),
                id is null ? null : new XElement("EmployeId", id), e.Login is null ? null : new XElement("Login", e.Login),
                new XElement("Action", e.Action), new XElement("Ressource", e.Ressource), new XElement("AdresseIp", e.AdresseIp),
                new XElement("Resultat", e.Resultat), new XElement("Libelle", e.Libelle), new XElement("Sensible", sensible)));
        }
        Ajouter(hash, entrees.Count.ToString(CultureInfo.InvariantCulture));
        var empreinte = Convert.ToHexStringLower(hash.GetHashAndReset());
        racine.Add(new XElement("Empreinte", new XAttribute("Algorithme", "SHA-256"), empreinte));
        return (Encoding.UTF8.GetBytes(new XDocument(new XDeclaration("1.0", "utf-8", null), racine).ToString()), empreinte);
    }

    /// <summary>Recalcule l'empreinte d'un fichier d'export ; lève <see cref="FormatException"/> si ce n'en est pas un.</summary>
    public static (string? Declaree, string Recalculee, int Nombre, string? Filtres) Lire(byte[] fichier)
    {
        XElement racine;
        try
        {
            using var lecteur = XmlReader.Create(new MemoryStream(fichier), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            racine = XElement.Load(lecteur);
        }
        catch (XmlException e)
        {
            throw new FormatException($"Fichier XML illisible : {e.Message}");
        }
        if (racine.Name.LocalName != "ExportAudit") throw new FormatException("Ce fichier n'est pas un export du journal d'audit.");

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string? A(string n) => (string?)racine.Attribute(n);
        var version = A("Version");
        if (version is not (null or VersionActuelle)) throw new FormatException("La version de cet export n'est pas reconnue par l'API.");
        var filtres = A("Filtres");
        AjouterEnTete(hash, version, A("Depuis") ?? "", A("Jusqua") ?? "", filtres, A("GenereLe") ?? "", A("GenerePar") ?? "");
        var nombre = 0;
        foreach (var e in racine.Elements("EntreeAudit"))
        {
            string? V(string n) => e.Element(n)?.Value;
            Ajouter(hash, V("Id") ?? "", V("Horodatage") ?? "", V("EmployeId"), V("Login"), V("Action") ?? "", V("Ressource") ?? "",
                V("AdresseIp") ?? "", V("Resultat") ?? "", V("Libelle"), V("Sensible"));
            nombre++;
        }
        Ajouter(hash, nombre.ToString(CultureInfo.InvariantCulture));
        return (racine.Element("Empreinte")?.Value.Trim(), Convert.ToHexStringLower(hash.GetHashAndReset()), nombre, filtres);
    }

    /// <summary>Comme l'API Core : en version 2, tout l'en-tête (filtres, date, auteur) est dans l'empreinte ; sans version, le format d'origine.</summary>
    private static void AjouterEnTete(IncrementalHash hash, string? version, string depuis, string jusqua, string? filtres, string genereLe, string generePar)
    {
        if (version is not null) Ajouter(hash, "ExportAudit", version, depuis, jusqua, filtres, genereLe, generePar);
        else if (string.IsNullOrEmpty(filtres)) Ajouter(hash, "ExportAudit", depuis, jusqua);
        else Ajouter(hash, "ExportAudit", depuis, jusqua, filtres);
    }

    /// <summary>Description des filtres au format de l'API Core (« q=…;sensible=true;famille=refus ») ; null sans filtre.</summary>
    public static string? Filtres(RechercheAudit r)
    {
        var d = new List<string>();
        if (!string.IsNullOrWhiteSpace(r.Texte)) d.Add("q=" + r.Texte.Trim());
        if (r.Filtre == FiltreAudit.Sensibles) d.Add("sensible=true");
        if (r.Filtre == FiltreAudit.Refuses) d.Add("famille=refus");
        return d.Count == 0 ? null : string.Join(';', d);
    }

    private static void Ajouter(IncrementalHash hash, params string?[] champs)
    {
        var ligne = new StringBuilder();
        foreach (var champ in champs)
        {
            var valeur = champ ?? string.Empty;
            ligne.Append(valeur.Length).Append(':').Append(valeur);
        }
        ligne.Append('\n');
        hash.AppendData(Encoding.UTF8.GetBytes(ligne.ToString()));
    }
}
