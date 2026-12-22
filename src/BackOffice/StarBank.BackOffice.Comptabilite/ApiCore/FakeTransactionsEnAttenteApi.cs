using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Les quatre transactions de Action-sensible.dc.html, saisies aujourd'hui, et un historique de 30 jours
/// toujours identique (graine fixe, dates relatives au jour de démarrage). Les décisions prises sont gardées
/// en mémoire tant que l'application tourne. ApiCore:Demo:EtatClients = « erreur » simule aussi une panne ici.
/// </summary>
public sealed class FakeTransactionsEnAttenteApi : ITransactionsEnAttenteApi
{
    public static Guid IdDe(int n) => Guid.Parse($"7a1e0c55-0000-4000-8000-{n:D12}");

    private sealed record Modele(int N, string Compte, string Client, string Operation, decimal Montant, string SaisiePar, int Heure, int Minute,
        string? CompteDestination = null, string? ClientDestination = null, string? Libelle = null, string? MotifSaisie = null);

    private static readonly Modele[] Maquette =
    [
        new(88213, "CPT-0074", "Établissements Commerciaux et Agricoles Houngbédji-Adjovi & Fils SARL (succursale de Porto-Novo)",
            "Remise de chèques multiples", 3_480_000m, "conseiller.02", 11, 15,
            MotifSaisie: "Remise de fin de mois des recettes de la succursale, bordereau joint."),
        new(88207, "CPT-0126", "Koffi Dossou", "Ouverture de compte épargne", 250_000m, "conseiller.02", 12, 41),
        new(88199, "CPT-0127", "Ghislain Zinsou", "Virement sortant", 1_200_000m, "conseiller.02", 10, 8, "CPT-0203", "Rosine Agbo"),
        new(88190, "CPT-0118", "Mireille Tossou", "Retrait au guichet", 95_000m, "guichet.01", 9, 12,
            Libelle: "Retrait d'espèces · cumul du jour au-delà du seuil"),
    ];

    private readonly IOptions<DemoOptions> _demo;
    private readonly TimeProvider _horloge;

    /// <summary>Décisions prises depuis le démarrage, par transaction.</summary>
    private readonly ConcurrentDictionary<Guid, DecisionPassee> _decisions = new();

    /// <summary>Décisions des 30 derniers jours, générées au démarrage.</summary>
    private readonly IReadOnlyList<DecisionPassee> _historique;

    public FakeTransactionsEnAttenteApi(IOptions<DemoOptions> demo, TimeProvider horloge)
    {
        _demo = demo;
        _horloge = horloge;
        _historique = Generer(Format.EnAgence(horloge.GetUtcNow()));
    }

    private void SimulerPanne()
    {
        if (string.Equals(_demo.Value.EtatClients?.Trim(), "erreur", StringComparison.OrdinalIgnoreCase))
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    private TransactionEnAttente EnAttente(Modele m)
    {
        var jour = Format.EnAgence(_horloge.GetUtcNow());
        return new TransactionEnAttente(IdDe(m.N), "TRX-" + m.N, m.Compte, m.Client, m.Operation, m.Montant, m.SaisiePar,
            new DateTimeOffset(jour.Year, jour.Month, jour.Day, m.Heure, m.Minute, 0, jour.Offset), m.CompteDestination, m.ClientDestination,
            m.Libelle, m.MotifSaisie);
    }

    public Task<IReadOnlyList<TransactionEnAttente>> ListerAsync(Validateur comptable, CancellationToken ct)
    {
        SimulerPanne();
        IReadOnlyList<TransactionEnAttente> liste = Maquette
            .Where(m => !_decisions.ContainsKey(IdDe(m.N)))
            .Select(EnAttente)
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

        var t = EnAttente(modele);
        var faite = _decisions.TryAdd(transactionId, new DecisionPassee(t.Id, t.Reference, t.Compte, t.Client, t.Operation, t.Montant,
            t.SaisiePar, t.SaisieLe, decision, comptable.Login, _horloge.GetUtcNow(), motif));
        return Task.FromResult(faite ? IssueDecision.Faite : IssueDecision.DejaTraitee);
    }

    public Task<PageHistorique> ListerHistoriqueAsync(Validateur comptable, RechercheHistorique r, CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = _horloge.GetUtcNow();
        var debut = DebutPeriode(r.Periode, maintenant);
        var periode = Toutes(maintenant).Where(d => d.DecideLe >= debut).ToList();

        var resume = new ResumeHistorique(
            periode.Count,
            periode.Count(d => d.Decision == DecisionTransaction.Valider),
            periode.Count(d => d.Decision == DecisionTransaction.Rejeter),
            periode.Where(d => d.Decision == DecisionTransaction.Valider).Sum(d => d.Montant));

        var texte = r.Texte?.Trim();
        var filtrees = periode
            .Where(d => r.Filtre switch
            {
                FiltreDecisions.Validees => d.Decision == DecisionTransaction.Valider,
                FiltreDecisions.Rejetees => d.Decision == DecisionTransaction.Rejeter,
                _ => true
            })
            .Where(d => string.IsNullOrEmpty(texte)
                || Contient(d.Reference, texte) || Contient(d.Client, texte) || Contient(d.Compte, texte)
                || Contient(d.SaisiePar, texte) || Contient(d.DecidePar, texte))
            .ToList();

        var taille = Math.Max(1, r.Taille);
        var pages = Math.Max(1, (int)Math.Ceiling(filtrees.Count / (double)taille));
        var page = Math.Clamp(r.Page, 1, pages);
        var contenu = filtrees.Skip((page - 1) * taille).Take(taille).ToList();
        return Task.FromResult(new PageHistorique(contenu, filtrees.Count, page, taille, resume));
    }

    public Task<DecisionPassee?> LireDecisionAsync(Validateur comptable, Guid transactionId, CancellationToken ct)
    {
        SimulerPanne();
        return Task.FromResult(Toutes(_horloge.GetUtcNow()).FirstOrDefault(d => d.Id == transactionId));
    }

    public async Task<EtatDuJour> LireEtatDuJourAsync(Validateur comptable, DateOnly jour, CancellationToken ct)
    {
        SimulerPanne();
        var maintenant = _horloge.GetUtcNow();
        var decisions = Toutes(maintenant)
            .Where(d => DateOnly.FromDateTime(Format.EnAgence(d.DecideLe).DateTime) == jour)
            .OrderBy(d => d.DecideLe)
            .ToList();
        var aujourdhui = DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime);
        var enAttente = jour == aujourdhui ? await ListerAsync(comptable, ct) : null;
        return new EtatDuJour(jour, decisions, enAttente, EspecesDemo(jour, maintenant));
    }

    private static readonly (string Reference, string Compte, string Client, bool Depot, decimal Montant, string Par, int Heure, int Minute)[] EspecesExecutees =
    [
        ("GUI-24101", "CPT-0133", "Rachida Bello", true, 150_000m, "guichet.01", 8, 5),
        ("GUI-24102", "CPT-0097", "Théodore Ahouandjinou", false, 200_000m, "guichet.01", 8, 22),
        ("GUI-24104", "CPT-0118", "Mireille Tossou", false, 95_000m, "guichet.01", 9, 12),
        ("GUI-24105", "CPT-0141", "Fifamè Kiki", true, 50_000m, "guichet.01", 9, 40),
        ("GUI-24107", "CPT-0102", "Sèna Agossou", true, 25_000m, "guichet.03", 10, 52),
    ];

    /// <summary>Mêmes espèces chaque jour de démonstration ; aujourd'hui, seulement celles déjà saisies à l'heure courante.</summary>
    private static EspecesGuichet EspecesDemo(DateOnly jour, DateTimeOffset maintenant)
    {
        var liste = EspecesExecutees
            .Select(e => new OperationExecutee(e.Reference, e.Compte, e.Client, e.Depot ? "Dépôt" : "Retrait", e.Montant, e.Par,
                new DateTimeOffset(jour.Year, jour.Month, jour.Day, e.Heure, e.Minute, 0, Format.HeureAgence)))
            .Where(o => o.SaisieLe <= maintenant)
            .OrderByDescending(o => o.SaisieLe)
            .ToList();
        return new EspecesGuichet(
            liste.Count(o => o.Operation == "Dépôt"), liste.Where(o => o.Operation == "Dépôt").Sum(o => o.Montant),
            liste.Count(o => o.Operation == "Retrait"), liste.Where(o => o.Operation == "Retrait").Sum(o => o.Montant), liste);
    }

    /// <summary>Début de la période, à minuit heure de l'agence : aujourd'hui, ou les 7 / 30 derniers jours, aujourd'hui compris.</summary>
    public static DateTimeOffset DebutPeriode(PeriodeHistorique p, DateTimeOffset maintenant)
    {
        var l = Format.EnAgence(maintenant);
        var minuit = new DateTimeOffset(l.Year, l.Month, l.Day, 0, 0, 0, l.Offset);
        return p switch
        {
            PeriodeHistorique.Aujourdhui => minuit,
            PeriodeHistorique.TrenteJours => minuit.AddDays(-29),
            _ => minuit.AddDays(-6),
        };
    }

    /// <summary>Les décisions déjà passées (rien dans le futur), les plus récentes d'abord.</summary>
    private IEnumerable<DecisionPassee> Toutes(DateTimeOffset maintenant) =>
        _decisions.Values.Concat(_historique.Where(d => d.DecideLe <= maintenant)).OrderByDescending(d => d.DecideLe);

    private static bool Contient(string source, string texte) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(source, texte, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    // ---------- Historique de démonstration ----------

    private static readonly (string Client, string Compte)[] Clients =
    [
        ("Akpédjé Houénou", "CPT-0091"), ("Rachida Bello", "CPT-0133"), ("Sèna Agossou", "CPT-0102"),
        ("Pharmacie du Port SARL", "CPT-0088"), ("Fifamè Kiki", "CPT-0141"), ("Coopérative Agricole de Bohicon", "CPT-0059"),
        ("Théodore Ahouandjinou", "CPT-0097"), ("Nadège Sossa", "CPT-0115"), ("Koffi Dossou", "CPT-0126"),
        ("Établissements Houngbédji-Adjovi & Fils SARL", "CPT-0074"), ("Ghislain Zinsou", "CPT-0127"), ("Mireille Tossou", "CPT-0118"),
    ];

    private static readonly (string Operation, int Min, int Max)[] Operations =
    [
        ("Virement sortant", 1_200_000, 8_000_000), ("Remise de chèques", 1_000_000, 5_000_000),
        ("Retrait au guichet", 50_000, 950_000), ("Dépôt d'espèces", 1_000_000, 6_000_000),
        ("Ouverture de compte épargne", 100_000, 500_000), ("Virement international", 2_000_000, 15_000_000),
    ];

    private static readonly string[] Saisies = ["conseiller.02", "conseiller.05", "guichet.01", "guichet.03"];
    private static readonly string[] Comptables = ["compta.01", "compta.02"];

    private static readonly string[] MotifsValidation =
    [
        "Pièces justificatives conformes, signature vérifiée sur le spécimen.",
        "Bénéficiaire connu, contrat de fourniture joint au dossier.",
        "Origine des fonds justifiée par la facture de vente jointe.",
        "Montant confirmé avec le client par téléphone, rappel au numéro du dossier.",
        "Opération habituelle pour ce client, dans la limite de son plafond.",
    ];

    private static readonly string[] MotifsRejet =
    [
        "Chèque non signé, à représenter par le client.",
        "Justificatif d'origine des fonds manquant : le conseiller doit le demander.",
        "Signature différente du spécimen enregistré, client à recontacter.",
        "Bénéficiaire non identifié : RIB incomplet sur l'ordre de virement.",
    ];

    private static IReadOnlyList<DecisionPassee> Generer(DateTimeOffset aujourdhui)
    {
        var alea = new Random(88_180);
        var liste = new List<DecisionPassee>();
        var numero = 88_180;
        for (var jour = 0; jour < 30; jour++)
        {
            var date = new DateTimeOffset(aujourdhui.Year, aujourdhui.Month, aujourdhui.Day, 0, 0, 0, aujourdhui.Offset).AddDays(-jour);
            // Pas de décision le dimanche ; aujourd'hui, seulement en début de matinée.
            var nombre = date.DayOfWeek == DayOfWeek.Sunday ? 0 : jour == 0 ? 2 : alea.Next(2, 6);
            var minutes = Enumerable.Range(0, nombre)
                .Select(_ => jour == 0 ? alea.Next(7 * 60 + 40, 8 * 60 + 50) : alea.Next(8 * 60 + 30, 17 * 60 + 30))
                .OrderDescending().ToList();
            foreach (var minute in minutes)
            {
                var (client, compte) = Clients[alea.Next(Clients.Length)];
                var (operation, min, max) = Operations[alea.Next(Operations.Length)];
                var montant = Math.Round(alea.Next(min, max) / 5_000m) * 5_000m;
                var rejet = alea.Next(5) == 0;
                var decideLe = date.AddMinutes(minute);
                var saisieLe = decideLe.AddMinutes(-alea.Next(20, 180));
                liste.Add(new DecisionPassee(IdDe(numero), "TRX-" + numero, compte, client, operation, montant,
                    Saisies[alea.Next(Saisies.Length)], saisieLe,
                    rejet ? DecisionTransaction.Rejeter : DecisionTransaction.Valider,
                    Comptables[alea.Next(Comptables.Length)], decideLe,
                    rejet ? MotifsRejet[alea.Next(MotifsRejet.Length)] : MotifsValidation[alea.Next(MotifsValidation.Length)]));
                numero -= alea.Next(1, 5);
            }
        }
        return liste;
    }
}
