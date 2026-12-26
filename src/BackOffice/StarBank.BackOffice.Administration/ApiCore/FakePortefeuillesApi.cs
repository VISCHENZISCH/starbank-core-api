using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Répartition de démonstration : trois conseillers actifs, un parti qui garde des clients, et des clients sans conseiller.
/// Les transferts sont gardés en mémoire. ApiCore:Demo:EtatClients = « erreur » simule une panne ; « vide » : aucun conseiller.
/// </summary>
public sealed class FakePortefeuillesApi(IOptions<DemoOptions> demo) : IPortefeuillesApi
{
    public static Guid IdDe(int n) => Guid.Parse($"5c1e7a20-0000-4000-8000-{n:D12}");

    private readonly Lock _verrou = new();
    private int _sansConseiller = 6;
    private readonly List<PortefeuilleConseiller> _portefeuilles =
    [
        new(IdDe(1), "EMP-021", "Mariam Zinsou", "conseiller.01", RolesApi.Conseiller, true, 248),
        new(IdDe(2), "EMP-024", "Rodrigue Ahouansou", "conseiller.02", RolesApi.Conseiller, true, 193),
        new(IdDe(3), "EMP-033", "Fifamè Gbaguidi", "conseiller.03", RolesApi.Conseiller, true, 0),
        new(IdDe(4), "EMP-012", "Serge Tossou", "conseiller.04", RolesApi.Conseiller, false, 87),
    ];

    private string? Etat => demo.Value.EtatClients?.Trim().ToLowerInvariant();

    public Task<RepartitionClients> LireAsync(CancellationToken ct)
    {
        if (Etat == "erreur") throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
        if (Etat == "vide") return Task.FromResult(new RepartitionClients(0, []));
        lock (_verrou)
            return Task.FromResult(new RepartitionClients(_sansConseiller,
                _portefeuilles.Where(p => p.ConseillerActif || p.Clients > 0).OrderBy(p => p.Nom, StringComparer.Ordinal).ToList()));
    }

    public Task<ResultatTransfert> TransfererAsync(Guid? de, Guid vers, string motif, CancellationToken ct)
    {
        if (Etat == "erreur") throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
        lock (_verrou)
        {
            var source = _portefeuilles.FindIndex(p => p.EmployeId == de);
            var cible = _portefeuilles.FindIndex(p => p.EmployeId == vers && p.ConseillerActif);
            if (cible < 0) return Refus("Le nouveau conseiller doit être un conseiller actif.");
            if (source == cible) return Refus("Choisissez deux conseillers différents.");
            var clients = de is null ? _sansConseiller : source < 0 ? 0 : _portefeuilles[source].Clients;
            if (clients == 0) return Refus("Aucun client à donner : ce portefeuille est vide.");
            if (de is null) _sansConseiller = 0;
            else _portefeuilles[source] = _portefeuilles[source] with { Clients = 0 };
            _portefeuilles[cible] = _portefeuilles[cible] with { Clients = _portefeuilles[cible].Clients + clients };
            return Task.FromResult(new ResultatTransfert(clients));
        }

        static Task<ResultatTransfert> Refus(string raison) => Task.FromResult(new ResultatTransfert(0, raison));
    }
}
