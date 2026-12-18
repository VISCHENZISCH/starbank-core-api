using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Les quatre transactions de Action-sensible.dc.html, saisies aujourd'hui. Les décisions sont gardées en mémoire
/// tant que l'application tourne. ApiCore:Demo:EtatClients = « erreur » simule aussi une panne ici.
/// </summary>
public sealed class FakeTransactionsEnAttenteApi(IOptions<DemoOptions> demo, TimeProvider horloge) : ITransactionsEnAttenteApi
{
    public static Guid IdDe(int n) => Guid.Parse($"7a1e0c55-0000-4000-8000-{n:D12}");

    private sealed record Modele(int N, string Reference, string Compte, string Client, string Operation, decimal Montant, string SaisiePar, int Heure, int Minute);

    private static readonly Modele[] Maquette =
    [
        new(88213, "TRX-88213", "CPT-0074", "Établissements Commerciaux et Agricoles Houngbédji-Adjovi & Fils SARL (succursale de Porto-Novo)",
            "Remise de chèques multiples", 3_480_000m, "conseiller.02", 11, 15),
        new(88207, "TRX-88207", "CPT-0126", "Koffi Dossou", "Ouverture de compte épargne", 250_000m, "conseiller.02", 12, 41),
        new(88199, "TRX-88199", "CPT-0127", "Ghislain Zinsou", "Virement sortant", 1_200_000m, "guichet.01", 10, 8),
        new(88190, "TRX-88190", "CPT-0118", "Mireille Tossou", "Retrait au guichet", 95_000m, "guichet.01", 9, 12),
    ];

    /// <summary>Transaction → décision prise.</summary>
    private readonly ConcurrentDictionary<Guid, DecisionTransaction> _decisions = new();

    private void SimulerPanne()
    {
        if (string.Equals(demo.Value.EtatClients?.Trim(), "erreur", StringComparison.OrdinalIgnoreCase))
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    public Task<IReadOnlyList<TransactionEnAttente>> ListerAsync(Validateur comptable, CancellationToken ct)
    {
        SimulerPanne();
        var jour = Format.EnAgence(horloge.GetUtcNow());
        IReadOnlyList<TransactionEnAttente> liste = Maquette
            .Where(m => !_decisions.ContainsKey(IdDe(m.N)))
            .Select(m => new TransactionEnAttente(IdDe(m.N), m.Reference, m.Compte, m.Client, m.Operation, m.Montant, m.SaisiePar,
                new DateTimeOffset(jour.Year, jour.Month, jour.Day, m.Heure, m.Minute, 0, jour.Offset)))
            .OrderBy(t => t.SaisieLe)
            .ToList();
        return Task.FromResult(liste);
    }

    public Task<IssueDecision> DeciderAsync(Validateur comptable, Guid transactionId, DecisionTransaction decision, string motif, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Maquette.FirstOrDefault(m => IdDe(m.N) == transactionId);
        if (modele is null) return Task.FromResult(IssueDecision.Introuvable);
        if (string.Equals(modele.SaisiePar, comptable.Login, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(IssueDecision.QuatreYeux);
        return Task.FromResult(_decisions.TryAdd(transactionId, decision) ? IssueDecision.Faite : IssueDecision.DejaTraitee);
    }
}
