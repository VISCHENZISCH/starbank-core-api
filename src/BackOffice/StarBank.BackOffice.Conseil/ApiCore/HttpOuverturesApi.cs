using System.Globalization;
using System.Net;
using System.Xml.Serialization;
using StarBank.BackOffice.Commun.ApiCore;

namespace StarBank.BackOffice.Conseil.ApiCore;

/// <summary>Demandes d'ouverture via l'API Core, en XML avec le jeton du conseiller.</summary>
public sealed class HttpOuverturesApi(HttpClient http, TimeProvider horloge) : XmlApiClient(http), IOuverturesApi
{
    public async Task<OuverturesEnAttente> ListerAsync(CancellationToken ct)
    {
        var x = await GetAsync<DemandesOuvertureXml>("api/ouvertures", ct);
        return new OuverturesEnAttente(x.Total, x.Demandes.Select(Convertir).ToList());
    }

    public async Task<int> CompterAsync(CancellationToken ct) => (await GetAsync<NombreOuverturesXml>("api/ouvertures/nombre", ct)).Nombre;

    public async Task<Ouverture?> LireAsync(Guid id, CancellationToken ct) =>
        await GetOuNullSi404Async<DemandeOuvertureXml>($"api/ouvertures/{id}", ct) is { } x ? Convertir(x) : null;

    public async Task<ResultatAcces> RefuserAsync(Guid id, string motif, CancellationToken ct)
    {
        try
        {
            await PostSansReponseAsync($"api/ouvertures/{id}/refus", new DecisionAccesRequete { Motif = motif }, ct);
            return ResultatAcces.Fait;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return ResultatAcces.Introuvable;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict)
        {
            return ResultatAcces.SansEffet;
        }
    }

    private Ouverture Convertir(DemandeOuvertureXml d) => new(d.Id, d.Reference,
        Enum.TryParse<Civilite>(d.Civilite, out var c) && Enum.IsDefined(c) ? c : null, d.Prenom, d.Nom,
        DateOnly.TryParseExact(d.DateNaissance, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var n) ? n : null,
        d.Email, d.Telephone, d.Ville,
        DateTimeOffset.TryParse(d.Recue, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var r) ? r.ToUniversalTime() : horloge.GetUtcNow());
}

// Copies des contrats XML de l'API Core (StarBank.Application.Ouvertures).

[XmlRoot("DemandeOuverture"), XmlType("DemandeOuverture")]
public sealed class DemandeOuvertureXml
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string? Civilite { get; set; }
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string? DateNaissance { get; set; }
    public string Email { get; set; } = string.Empty;
    public string Telephone { get; set; } = string.Empty;
    public string Ville { get; set; } = string.Empty;
    public string? Recue { get; set; }
}

[XmlRoot("DemandesOuverture")]
public sealed class DemandesOuvertureXml
{
    public int Total { get; set; }

    [XmlArray("Demandes"), XmlArrayItem("DemandeOuverture")]
    public List<DemandeOuvertureXml> Demandes { get; set; } = [];
}

[XmlRoot("NombreOuvertures")]
public sealed class NombreOuverturesXml
{
    public int Nombre { get; set; }
}
