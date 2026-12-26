using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;

namespace StarBank.BackOffice.Conseil.ApiCore;

/// <summary>
/// Trois demandes de démonstration, traitées en mémoire. Celles acceptées sont lues dans <see cref="FakeClientsApi"/>, qui crée
/// le client. ApiCore:Demo:EtatClients = « erreur » simule une panne.
/// </summary>
public sealed class FakeOuverturesApi(IOptions<DemoOptions> demo, TimeProvider horloge, IClientsApi clients) : IOuverturesApi
{
    public static Guid IdDe(int n) => Guid.Parse($"0fe7a1d0-0000-4000-8000-{n:D12}");

    private readonly DateTimeOffset _depart = horloge.GetUtcNow();
    private readonly ConcurrentDictionary<Guid, bool> _refusees = new();

    private List<Ouverture> EnAttente()
    {
        if (string.Equals(demo.Value.EtatClients?.Trim(), "erreur", StringComparison.OrdinalIgnoreCase))
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
        return new List<Ouverture>
        {
            new(IdDe(1), "DEM-7KQ2MXRA", Civilite.Madame, "Prisca", "Ahouansou", new DateOnly(1996, 3, 21), "prisca.ahouansou@mail.bj", "2290166012204", "Porto-Novo", _depart.AddDays(-2)),
            new(IdDe(2), "DEM-H4TZ9PLC", Civilite.Monsieur, "Romaric", "Gbaguidi", new DateOnly(1988, 11, 2), "romaric.gbaguidi@mail.bj", "0166012205", "Parakou", _depart.AddHours(-20)),
            new(IdDe(3), "DEM-WN6E3BVF", Civilite.Madame, "Sènami", "Kpadé", new DateOnly(2001, 7, 9), "senami.kpade@mail.bj", "2290166012206", "Cotonou", _depart.AddMinutes(-35)),
        }.Where(o => !Traitee(o.Id)).ToList();
    }

    private bool Traitee(Guid id) => _refusees.ContainsKey(id) || clients is FakeClientsApi f && f.OuverturesAcceptees.ContainsKey(id);

    public Task<OuverturesEnAttente> ListerAsync(CancellationToken ct)
    {
        var demandes = EnAttente();
        return Task.FromResult(new OuverturesEnAttente(demandes.Count, demandes));
    }

    public Task<int> CompterAsync(CancellationToken ct) => Task.FromResult(EnAttente().Count);

    public Task<Ouverture?> LireAsync(Guid id, CancellationToken ct) => Task.FromResult(EnAttente().FirstOrDefault(o => o.Id == id));

    public Task<ResultatAcces> RefuserAsync(Guid id, string motif, CancellationToken ct)
    {
        if (Traitee(id)) return Task.FromResult(ResultatAcces.SansEffet);
        if (EnAttente().All(o => o.Id != id)) return Task.FromResult(ResultatAcces.Introuvable);
        return Task.FromResult(_refusees.TryAdd(id, true) ? ResultatAcces.Fait : ResultatAcces.SansEffet);
    }
}
