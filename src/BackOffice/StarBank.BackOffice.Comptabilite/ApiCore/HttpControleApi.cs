using System.Globalization;
using System.Net;
using StarBank.BackOffice.Commun.ApiCore;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>Contrôle interne via l'API Core, en XML avec le jeton du comptable.</summary>
public sealed class HttpControleApi(HttpClient http) : XmlApiClient(http), IControleApi
{
    public async Task<ControleInterne> LireAsync(CancellationToken ct)
    {
        var x = await GetAsync<ControleInterneXml>("api/controle", ct);
        return new ControleInterne(Instant(x.VerifieLe), x.Comptes, x.NombreSoldesFaux,
            x.SoldesFaux.Select(s => new SoldeFaux(s.NumeroCompte, s.Client, s.Solde, s.SoldeCalcule)).ToList(),
            x.Caisses.Select(Convertir).ToList(),
            x.DernierControle is { } d ? new ControleAutomatique(Instant(d.FaitLe), d.Comptes, d.SoldesFaux) : null);
    }

    public async Task<int> CompterAsync(CancellationToken ct)
    {
        var x = await GetAsync<PointsAControlerXml>("api/controle/nombre", ct);
        return x.SoldesFaux + x.Caisses;
    }

    public Task<string?> ExpliquerAsync(Validateur comptable, Guid caisse, string motif, CancellationToken ct) =>
        ActionAsync($"api/controle/caisses/{caisse}/explication", new ExplicationEcartRequete { Motif = motif }, ct);

    public Task<string?> CloturerAsync(Validateur comptable, Guid caisse, decimal comptees, string motif, CancellationToken ct) =>
        ActionAsync($"api/controle/caisses/{caisse}/cloture", new ClotureAbsentRequete { EspecesComptees = comptees, Motif = motif }, ct);

    private async Task<string?> ActionAsync<T>(string chemin, T corps, CancellationToken ct) where T : class
    {
        try
        {
            await PostSansReponseAsync(chemin, corps, ct);
            return null;
        }
        catch (ApiCoreException e) when (e.EstRefusMetier || e.Statut is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
        {
            return e.Probleme?.Detail ?? "L'API Core a refusé la demande.";
        }
    }

    private static CaisseControlee Convertir(CaisseControleeXml c) => new(
        c.Id, DateOnly.ParseExact(c.Jour, "yyyy-MM-dd", CultureInfo.InvariantCulture), c.Guichetier,
        Enum.Parse<EtatCaisseControlee>(c.Etat), c.EspecesAttendues, c.EspecesComptees,
        c.Motif, c.ExpliquePar, c.ExpliqueLe is { } le ? Instant(le) : null, c.ClotureePar);

    private static DateTimeOffset Instant(DateTime d) =>
        new(d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime(), TimeSpan.Zero);
}
