using System.Globalization;
using System.Xml.Serialization;

namespace StarBank.BackOffice.Commun.ApiCore.TableauDeBord;

/// <summary>
/// Tableau de bord du conseiller via l'API Core (GET api/conseillers/{id}/tableau-de-bord?periode=&amp;echelle=), en XML avec le jeton
/// de l'employé : un conseiller passe son identifiant, l'administrateur l'identifiant nul (00000000-0000-0000-0000-000000000000)
/// pour tous les portefeuilles. Les tâches PieceExpiree et RendezVous ne viennent pas de l'API (elle ne connaît ni date d'expiration
/// de pièce ni rendez-vous) : elles n'apparaissent pas. Énumérations et dates sont lues en texte ; une valeur inconnue est écartée
/// (tâche) ou ramenée à une valeur neutre (sens) sans faire échouer toute la lecture.
/// </summary>
public sealed class HttpTableauDeBordApi(HttpClient http) : XmlApiClient(http), ITableauDeBordApi
{
    public async Task<TableauDeBordConseiller> LireAsync(Guid conseillerId, PeriodeTableau periode, EchelleEncours echelle, CancellationToken ct)
    {
        var xml = await GetAsync<TableauDeBordXml>($"api/conseillers/{conseillerId}/tableau-de-bord?periode={periode}&echelle={echelle}", ct);
        return new TableauDeBordConseiller(
            Instant(xml.AuDate) ?? DateTimeOffset.UtcNow,
            xml.Clients, xml.Encours, xml.VariationEncoursPourcent,
            xml.NouveauxClients, xml.NouveauxClientsPeriodePrecedente,
            xml.ComptesOuverts, xml.ComptesEpargneOuverts, xml.AccesEnLigneActifs,
            xml.SerieEncours.Select(p => new PointEncours(Jour(p.Date), p.Encours, p.EnCours)).ToList(),
            xml.Taches
                .Where(t => Enum.TryParse<TypeTache>(t.Type, out var type) && Enum.IsDefined(type))
                .Select(t => new TacheConseiller(Enum.Parse<TypeTache>(t.Type), t.Titre ?? "", t.Detail ?? "", t.ClientId))
                .ToList(),
            xml.Activites.Select(a => new ActiviteRecente(
                a.Client ?? "", a.Operation ?? "", Vide(a.NumeroCompte), a.Montant,
                Lire(a.Sens, SensOperation.Neutre), Lire(a.Statut, StatutOperation.EnAttente),
                Instant(a.Date) ?? DateTimeOffset.UtcNow)).ToList());
    }

    private static string? Vide(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();

    private static DateOnly Jour(string? texte) =>
        DateOnly.TryParseExact(texte?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var j) ? j : default;

    /// <summary>Les heures de l'API sont en UTC ; sans indication de fuseau, on les lit comme telles.</summary>
    private static DateTimeOffset? Instant(string? texte) =>
        DateTimeOffset.TryParse(texte, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.ToUniversalTime() : null;

    private static T Lire<T>(string? texte, T parDefaut) where T : struct, Enum =>
        Enum.TryParse<T>(texte, out var v) && Enum.IsDefined(v) ? v : parDefaut;
}

// Copie du contrat XML de l'API Core (le back-office ne référence aucun projet de l'API).

[XmlRoot("TableauDeBord")]
public sealed class TableauDeBordXml
{
    public string? AuDate { get; set; }
    public int Clients { get; set; }
    public decimal Encours { get; set; }
    public decimal VariationEncoursPourcent { get; set; }
    public int NouveauxClients { get; set; }
    public int NouveauxClientsPeriodePrecedente { get; set; }
    public int ComptesOuverts { get; set; }
    public int ComptesEpargneOuverts { get; set; }
    public int AccesEnLigneActifs { get; set; }

    [XmlArray("SerieEncours"), XmlArrayItem("Point")]
    public List<PointEncoursXml> SerieEncours { get; set; } = [];

    [XmlArray("Taches"), XmlArrayItem("Tache")]
    public List<TacheXml> Taches { get; set; } = [];

    [XmlArray("Activites"), XmlArrayItem("Activite")]
    public List<ActiviteXml> Activites { get; set; } = [];
}

public sealed class PointEncoursXml
{
    /// <summary>yyyy-MM-dd.</summary>
    public string? Date { get; set; }
    public decimal Encours { get; set; }
    public bool EnCours { get; set; }
}

public sealed class TacheXml
{
    public string Type { get; set; } = string.Empty;
    public string? Titre { get; set; }
    public string? Detail { get; set; }
    public Guid? ClientId { get; set; }
}

public sealed class ActiviteXml
{
    public string? Client { get; set; }
    public string? Operation { get; set; }
    public string? NumeroCompte { get; set; }
    public decimal Montant { get; set; }

    /// <summary>Credit, Debit ou Neutre.</summary>
    public string? Sens { get; set; }

    /// <summary>Validee, EnAttente ou Rejetee.</summary>
    public string? Statut { get; set; }
    public string? Date { get; set; }
}
