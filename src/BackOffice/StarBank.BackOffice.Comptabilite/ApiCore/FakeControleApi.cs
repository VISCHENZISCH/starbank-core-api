using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Contrôle interne de démonstration : un solde faux, deux écarts de caisse, une caisse oubliée et un écart déjà expliqué.
/// Les explications et les clôtures sont gardées en mémoire. ApiCore:Demo:EtatClients = « erreur » simule une panne ; « vide » : rien à signaler.
/// </summary>
public sealed class FakeControleApi(IOptions<DemoOptions> demo, TimeProvider horloge) : IControleApi
{
    public static Guid IdDe(int n) => Guid.Parse($"7b2d4c10-0000-4000-8000-{n:D12}");

    private readonly ConcurrentDictionary<Guid, (string Par, DateTimeOffset Le, string Motif)> _explications = new();

    private readonly ConcurrentDictionary<Guid, (string Par, decimal Comptees)> _clotures = new();

    /// <summary>Espèces que devait contenir la caisse oubliée de la démonstration.</summary>
    public const decimal AttenduOubliee = 1_250_000m;

    private string? Etat => demo.Value.EtatClients?.Trim().ToLowerInvariant();

    public Task<ControleInterne> LireAsync(CancellationToken ct)
    {
        if (Etat == "erreur") throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
        var maintenant = horloge.GetUtcNow();
        var agence = Format.EnAgence(maintenant);
        var jour = DateOnly.FromDateTime(agence.DateTime);
        var sixHeures = new DateTimeOffset(agence.Year, agence.Month, agence.Day, 6, 0, 0, Format.HeureAgence);
        var controle = sixHeures <= maintenant ? sixHeures : sixHeures.AddDays(-1);
        if (Etat == "vide")
            return Task.FromResult(new ControleInterne(maintenant, 248, 0, [], [], new ControleAutomatique(controle, 248, 0)));

        CaisseControlee[] caisses =
        [
            new(IdDe(1), jour.AddDays(-1), "guichet.02", EtatCaisseControlee.AExpliquer, 3_420_000m, 3_410_000m),
            new(IdDe(2), jour.AddDays(-2), "guichet.06", EtatCaisseControlee.AExpliquer, 1_875_000m, 1_877_500m),
            new(IdDe(3), jour.AddDays(-3), "guichet.03", EtatCaisseControlee.NonCloturee, null, null),
            new(IdDe(4), jour.AddDays(-8), "guichet.01", EtatCaisseControlee.Expliquee, 2_150_000m, 2_145_000m,
                "Billet de 5 000 F rendu en trop à un client, qui l'a rapporté le lendemain.", "compta.02", maintenant.AddDays(-7)),
        ];
        return Task.FromResult(new ControleInterne(maintenant, 248, 1,
            [new SoldeFaux("SB-0104-2271-88", "Coopérative Agricole de Bohicon", 12_480_000m, 12_430_000m)],
            caisses.Where(c => !_clotures.TryGetValue(c.Id, out var x) || x.Comptees != AttenduOubliee)
                .Select(c => _clotures.TryGetValue(c.Id, out var x)
                    ? c with { Etat = EtatCaisseControlee.AExpliquer, EspecesAttendues = AttenduOubliee, EspecesComptees = x.Comptees, ClotureePar = x.Par } : c)
                .Select(c => _explications.TryGetValue(c.Id, out var e)
                ? c with { Etat = EtatCaisseControlee.Expliquee, Motif = e.Motif, ExpliquePar = e.Par, ExpliqueLe = e.Le } : c)
                .OrderBy(c => c.Etat == EtatCaisseControlee.Expliquee).ThenByDescending(c => c.Jour).ToList(),
            new ControleAutomatique(controle, 248, 1)));
    }

    public async Task<int> CompterAsync(CancellationToken ct)
    {
        var c = await LireAsync(ct);
        return c.NombreSoldesFaux + c.Caisses.Count(x => x.Etat != EtatCaisseControlee.Expliquee);
    }

    public async Task<string?> CloturerAsync(Validateur comptable, Guid caisse, decimal comptees, string motif, CancellationToken ct) =>
        (await LireAsync(ct)).Caisses.Any(c => c.Id == caisse && c.Etat == EtatCaisseControlee.NonCloturee)
        && _clotures.TryAdd(caisse, (comptable.Login, comptees))
            ? null
            : "La caisse de ce jour est déjà clôturée.";

    public async Task<string?> ExpliquerAsync(Validateur comptable, Guid caisse, string motif, CancellationToken ct) =>
        _clotures.TryGetValue(caisse, out var x) && x.Par == comptable.Login
            ? "Vous avez compté cette caisse : son écart doit être expliqué par une autre personne."
            : (await LireAsync(ct)).Caisses.Any(c => c.Id == caisse && c.Etat == EtatCaisseControlee.AExpliquer)
        && _explications.TryAdd(caisse, (comptable.Login, horloge.GetUtcNow(), motif))
            ? null
            : "Cette caisse n'a pas ou plus d'écart à expliquer.";
}
