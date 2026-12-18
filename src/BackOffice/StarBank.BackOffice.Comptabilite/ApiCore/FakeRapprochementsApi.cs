using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Deux relevés de démonstration, datés du dernier jour ouvré (la veille, ou le samedi si l'on est lundi) :
/// la chambre de compensation (dix lignes) et le correspondant (six lignes), toujours identiques.
/// Les justifications sont gardées en mémoire tant que l'application tourne.
/// ApiCore:Demo:EtatClients = « erreur » simule une panne ; « vide » : relevés sans aucune ligne.
/// </summary>
public sealed class FakeRapprochementsApi(IOptions<DemoOptions> demo, TimeProvider horloge) : IRapprochementsApi
{
    public static Guid IdDe(int n) => Guid.Parse($"5a9c0e11-0000-4000-8000-{n:D12}");

    private sealed record Modele(int N, string? Interne, string? Externe, string Libelle, decimal? Banque, decimal? Releve, StatutRapprochement Statut,
        string? JustifiePar = null, string? Motif = null);

    private static readonly Modele[] Compensation =
    [
        new(1, "TRX-88150", "0041", "Chèque remis · Pharmacie du Port SARL", 1_250_000m, 1_250_000m, StatutRapprochement.Rapprochee),
        new(2, "TRX-88152", "0043", "Virement sortant · Ghislain Zinsou", -1_200_000m, -1_200_000m, StatutRapprochement.Rapprochee),
        new(3, "TRX-88155", "0047", "Chèque remis · Coopérative Agricole de Bohicon", 3_480_000m, 3_430_000m, StatutRapprochement.EcartMontant),
        new(4, "TRX-88158", "0049", "Virement sortant · Théodore Ahouandjinou", -2_750_000m, -2_750_000m, StatutRapprochement.Rapprochee),
        new(5, "TRX-88161", null, "Chèque remis · Akpédjé Houénou", 450_000m, null, StatutRapprochement.AbsenteDuReleve),
        new(6, null, "0052", "Frais de compensation de décembre", null, -18_500m, StatutRapprochement.AbsenteDesEcritures),
        new(7, "TRX-88163", "0053", "Virement entrant · Sèna Agossou", 600_000m, 600_000m, StatutRapprochement.Rapprochee),
        new(8, "TRX-88166", "0055", "Chèque impayé · Koffi Dossou", -320_000m, -320_000m, StatutRapprochement.Rapprochee),
        new(9, "TRX-88170", "0060", "Virement sortant · Nadège Sossa", -800_000m, -805_000m, StatutRapprochement.EcartMontant,
            "compta.02", "Frais du correspondant de 5 000 F prélevés à la source, avis de débit n° 7781 reçu."),
        new(10, "TRX-88172", "0061", "Chèque remis · Fifamè Kiki", 95_000m, 95_000m, StatutRapprochement.Rapprochee),
    ];

    private static readonly Modele[] Correspondant =
    [
        new(101, "TRX-88140", "77120", "Virement international · Établissements Houngbédji-Adjovi & Fils SARL", -8_400_000m, -8_400_000m, StatutRapprochement.Rapprochee),
        new(102, "TRX-88144", "77124", "Virement international reçu · Pharmacie du Port SARL", 5_200_000m, 5_200_000m, StatutRapprochement.Rapprochee),
        new(103, "TRX-88147", "77127", "Virement international · Coopérative Agricole de Bohicon", -12_600_000m, -12_625_000m, StatutRapprochement.EcartMontant),
        new(104, null, "77130", "Commission de tenue du compte nostro", null, -35_000m, StatutRapprochement.AbsenteDesEcritures),
        new(105, "TRX-88149", "77131", "Virement international reçu · Ghislain Zinsou", 2_100_000m, 2_100_000m, StatutRapprochement.Rapprochee),
        new(106, "TRX-88151", null, "Virement international · Mireille Tossou", -1_750_000m, null, StatutRapprochement.AbsenteDuReleve),
    ];

    private sealed record Justification(string Par, DateTimeOffset Le, string Motif);

    private readonly ConcurrentDictionary<Guid, Justification> _justifications = new();

    private string? Etat => demo.Value.EtatClients?.Trim().ToLowerInvariant();

    private void SimulerPanne()
    {
        if (Etat == "erreur")
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    /// <summary>Dernier jour ouvré avant aujourd'hui (pas de compensation le dimanche).</summary>
    public static DateOnly DateReleve(DateTimeOffset maintenant)
    {
        var veille = DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime).AddDays(-1);
        return veille.DayOfWeek == DayOfWeek.Sunday ? veille.AddDays(-1) : veille;
    }

    private LigneRapprochement Ligne(Modele m, SourceReleve source, DateOnly date, DateTimeOffset recu)
    {
        var externe = m.Externe is null ? null
            : source == SourceReleve.Compensation ? $"SICA-{date:yyMMdd}-{m.Externe}" : $"ECO-{m.Externe}";
        var ligne = new LigneRapprochement(IdDe(m.N), m.Interne, externe, m.Libelle, date, m.Banque, m.Releve, m.Statut);
        if (m.Motif is not null)
            return ligne with { Statut = StatutRapprochement.Justifiee, StatutInitial = m.Statut, JustifiePar = m.JustifiePar, JustifieLe = recu.AddMinutes(48), Motif = m.Motif };
        if (_justifications.TryGetValue(ligne.Id, out var j))
            return ligne with { Statut = StatutRapprochement.Justifiee, StatutInitial = m.Statut, JustifiePar = j.Par, JustifieLe = j.Le, Motif = j.Motif };
        return ligne;
    }

    public Task<ReleveRapproche> LireAsync(Validateur comptable, SourceReleve source, CancellationToken ct)
    {
        SimulerPanne();
        var date = DateReleve(horloge.GetUtcNow());
        var aujourdhui = date.AddDays(date.DayOfWeek == DayOfWeek.Saturday ? 2 : 1);
        var recu = new DateTimeOffset(aujourdhui.Year, aujourdhui.Month, aujourdhui.Day, source == SourceReleve.Compensation ? 7 : 8,
            source == SourceReleve.Compensation ? 30 : 5, 0, Format.HeureAgence);
        var modeles = Etat == "vide" ? Array.Empty<Modele>() : source == SourceReleve.Compensation ? Compensation : Correspondant;
        var lignes = modeles.Select(m => Ligne(m, source, date, recu)).ToList();
        return Task.FromResult(new ReleveRapproche(
            source,
            source == SourceReleve.Compensation ? "Chambre de compensation SICA-UEMOA" : "Correspondant Ecobank Bénin (compte nostro)",
            source == SourceReleve.Compensation ? $"SICA-{date:yyMMdd}" : $"ECO-REL-{date:yyMMdd}",
            date, recu,
            lignes.Sum(l => l.MontantBanque ?? 0m), lignes.Sum(l => l.MontantReleve ?? 0m),
            lignes));
    }

    public Task<IssueJustification> JustifierAsync(Validateur comptable, Guid ligne, string motif, CancellationToken ct)
    {
        SimulerPanne();
        var modele = Compensation.Concat(Correspondant).FirstOrDefault(m => IdDe(m.N) == ligne);
        if (modele is null) return Task.FromResult(IssueJustification.Introuvable);
        if (modele.Statut == StatutRapprochement.Rapprochee || modele.Motif is not null) return Task.FromResult(IssueJustification.RienAJustifier);
        var faite = _justifications.TryAdd(ligne, new Justification(comptable.Login, horloge.GetUtcNow(), motif));
        return Task.FromResult(faite ? IssueJustification.Faite : IssueJustification.RienAJustifier);
    }
}
