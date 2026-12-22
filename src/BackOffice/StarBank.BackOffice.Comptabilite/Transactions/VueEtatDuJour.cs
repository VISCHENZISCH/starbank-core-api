using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Comptabilite.ApiCore;

namespace StarBank.BackOffice.Comptabilite.Transactions;

public sealed record KpiEtatVue(string Libelle, string Valeur, string Unite, string Sous, TendanceKpi Tendance);

/// <summary>Une ligne de synthèse (par opération ou par comptable).</summary>
public sealed record SyntheseVue(string Libelle, int Validees, string MontantValide, int Rejetees, string MontantRejete)
{
    /// <summary>« 1 validée · 0 rejetée », « 2 validées · 3 rejetées ».</summary>
    public string Decompte => $"{VueEtatDuJour.Nombre(Validees, "validée")} · {VueEtatDuJour.Nombre(Rejetees, "rejetée")}";
}

public sealed record RejetVue(string Reference, string Client, string Compte, string Operation, string Montant, string Par, string Motif);

public sealed record OperationExecuteeVue(string Reference, string Heure, string Client, string Compte, string Operation, string Montant, bool Credit, string Par);

/// <summary>Espèces du guichet exécutées sous le seuil, sans validation : totaux et liste de la journée.</summary>
public sealed record EspecesGuichetVue(string Depots, string MontantDepots, string Retraits, string MontantRetraits, IReadOnlyList<OperationExecuteeVue> Operations);

/// <summary>État du jour de la comptabilité (pas de maquette : DESIGN.md), déjà mis en forme. Export CSV inclus.</summary>
public sealed class VueEtatDuJour
{
    public const string UrlBase = "/Comptabilite/EtatDuJour";

    /// <summary>On remonte jusqu'à 29 jours en arrière (l'historique en garde 30, aujourd'hui compris).</summary>
    public const int JoursConsultables = 30;

    public required DateOnly Jour { get; init; }
    public required string Titre { get; init; }
    public string SurTitre { get; init; } = string.Empty;
    public string SousTitre { get; init; } = string.Empty;
    public string? UrlPrecedent { get; init; }
    public string? UrlSuivant { get; init; }
    public string UrlCsv => Adresse(Jour, csv: true);
    public string Url => Adresse(Jour);
    public IReadOnlyList<KpiEtatVue> Kpis { get; init; } = [];
    public IReadOnlyList<SyntheseVue> ParOperation { get; init; } = [];
    public SyntheseVue? Total { get; init; }

    /// <summary>Montant validé par opération, du plus grand au plus petit ; nul avec moins de trois opérations (le tableau suffit).</summary>
    public HistogrammeVue? Validations { get; init; }
    public IReadOnlyList<SyntheseVue> ParComptable { get; init; } = [];
    public IReadOnlyList<RejetVue> Rejets { get; init; } = [];

    /// <summary>Null si l'API ne donne pas les espèces du guichet.</summary>
    public EspecesGuichetVue? Especes { get; init; }

    /// <summary>Vrai s'il n'y a aucune décision (les espèces du guichet, elles, peuvent exister).</summary>
    public bool Vide { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    /// <summary>L'export contient les décisions et les espèces exécutées du jour.</summary>
    public bool PeutExporter => !EnErreur && (!Vide || Especes is { Operations.Count: > 0 });

    private static readonly string[] LibellesKpi = ["DÉCISIONS", "MONTANT VALIDÉ", "MONTANT REJETÉ", "EN ATTENTE"];

    /// <summary>« 0 validée », « 1 validée », « 2 validées ».</summary>
    public static string Nombre(int n, string mot) => $"{n} {mot}{(n > 1 ? "s" : "")}";

    public static DateOnly Aujourdhui(DateTimeOffset maintenant) => DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime);

    /// <summary>« 2026-12-17 » dans la fenêtre consultable ; toute autre valeur (format, futur, trop ancien) donne aujourd'hui.</summary>
    public static DateOnly LireJour(string? code, DateTimeOffset maintenant)
    {
        var aujourdhui = Aujourdhui(maintenant);
        if (!DateOnly.TryParseExact(code, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var jour)) return aujourdhui;
        return jour > aujourdhui || jour < aujourdhui.AddDays(-(JoursConsultables - 1)) ? aujourdhui : jour;
    }

    /// <summary>« /Comptabilite/EtatDuJour?jour=2026-12-17 » ; export : « ?handler=Csv&amp;jour=… ».</summary>
    public static string Adresse(DateOnly jour, bool csv = false)
    {
        var parametres = new List<string>();
        if (csv) parametres.Add("handler=Csv");
        parametres.Add("jour=" + jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return UrlBase + "?" + string.Join('&', parametres);
    }

    /// <summary>« jeudi 17 décembre 2026 ».</summary>
    public static string DateLongue(DateOnly jour) =>
        $"{CultureInfo.GetCultureInfo("fr-FR").DateTimeFormat.GetDayName(jour.DayOfWeek)} {jour.Day} {Format.Mois[jour.Month - 1]} {jour.Year}";

    private static (string? Precedent, string? Suivant) Navigation(DateOnly jour, DateOnly aujourdhui) => (
        jour > aujourdhui.AddDays(-(JoursConsultables - 1)) ? Adresse(jour.AddDays(-1)) : null,
        jour < aujourdhui ? (jour.AddDays(1) == aujourdhui ? UrlBase : Adresse(jour.AddDays(1))) : null);

    private static SyntheseVue Synthese(string libelle, IEnumerable<DecisionPassee> decisions)
    {
        var liste = decisions.ToList();
        var validees = liste.Where(d => d.Decision == DecisionTransaction.Valider).ToList();
        var rejetees = liste.Where(d => d.Decision == DecisionTransaction.Rejeter).ToList();
        return new SyntheseVue(libelle, validees.Count, Format.Francs(validees.Sum(d => d.Montant)),
            rejetees.Count, Format.Francs(rejetees.Sum(d => d.Montant)));
    }

    public static VueEtatDuJour Depuis(EtatDuJour e, DateTimeOffset maintenant)
    {
        var aujourdhui = Aujourdhui(maintenant);
        var estAujourdhui = e.Jour == aujourdhui;
        var (precedent, suivant) = Navigation(e.Jour, aujourdhui);
        var validees = e.Decisions.Where(d => d.Decision == DecisionTransaction.Valider).ToList();
        var rejetees = e.Decisions.Where(d => d.Decision == DecisionTransaction.Rejeter).ToList();
        var heure = Format.EnAgence(maintenant).ToString("HH\\:mm", CultureInfo.InvariantCulture);

        KpiEtatVue enAttente = e.EnAttente is { } attente
            ? new("EN ATTENTE", Format.Entier(attente.Count), "",
                attente.Count == 0 ? "rien à valider" : $"{Format.Millions(attente.Sum(t => t.Montant))} FCFA à valider",
                attente.Count > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre)
            : new("EN ATTENTE", "—", "", "journée close", TendanceKpi.Vide);

        return new VueEtatDuJour
        {
            Jour = e.Jour,
            Titre = "État du jour",
            SurTitre = "Comptabilité · " + DateLongue(e.Jour),
            SousTitre = estAujourdhui
                ? $"Arrêté à {heure} : les décisions de la journée et ce qui reste à valider."
                : "Journée close : les décisions prises ce jour-là, à l'heure de l'agence.",
            UrlPrecedent = precedent,
            UrlSuivant = suivant,
            Kpis =
            [
                new("DÉCISIONS", Format.Entier(e.Decisions.Count), "",
                    e.Decisions.Count == 0 ? "aucune décision" : $"{Nombre(validees.Count, "validée")} · {Nombre(rejetees.Count, "rejetée")}", TendanceKpi.Neutre),
                new("MONTANT VALIDÉ", (validees.Sum(d => d.Montant) / 1_000_000m).ToString("0.0", Format.Nombres), " M FCFA",
                    validees.Count switch { 0 => "aucune validation", 1 => "1 transaction", var n => $"{n} transactions" }, TendanceKpi.Neutre),
                new("MONTANT REJETÉ", (rejetees.Sum(d => d.Montant) / 1_000_000m).ToString("0.0", Format.Nombres), " M FCFA",
                    rejetees.Count switch { 0 => "aucun rejet", 1 => "1 transaction", var n => $"{n} transactions" }, TendanceKpi.Neutre),
                enAttente,
            ],
            ParOperation = e.Decisions.GroupBy(d => d.Operation).OrderBy(g => g.Key, StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), false))
                .Select(g => Synthese(g.Key, g)).ToList(),
            Validations = Repartition(e.Decisions),
            Total = e.Decisions.Count == 0 ? null : Synthese("Total", e.Decisions),
            ParComptable = e.Decisions.GroupBy(d => d.DecidePar).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => Synthese(g.Key, g)).ToList(),
            Rejets = rejetees.Select(d => new RejetVue(d.Reference, d.Client, d.Compte, d.Operation, Format.Francs(d.Montant),
                $"{d.DecidePar} · {Format.EnAgence(d.DecideLe).ToString("HH\\:mm", CultureInfo.InvariantCulture)}", d.Motif)).ToList(),
            Vide = e.Decisions.Count == 0,
            Especes = e.Especes is { } esp
                ? new EspecesGuichetVue(Nombre(esp.Depots, "dépôt"), Format.Francs(esp.MontantDepots), Nombre(esp.Retraits, "retrait"), Format.Francs(esp.MontantRetraits),
                    esp.Operations.Select(o => new OperationExecuteeVue(o.Reference,
                        Format.EnAgence(o.SaisieLe).ToString("HH\\:mm", CultureInfo.InvariantCulture), o.Client, o.Compte, o.Operation,
                        Format.Francs(o.Montant), o.Operation == "Dépôt", o.SaisiePar)).ToList())
                : null,
        };
    }

    private static HistogrammeVue? Repartition(IReadOnlyList<DecisionPassee> decisions)
    {
        var montants = decisions.Where(d => d.Decision == DecisionTransaction.Valider).GroupBy(d => d.Operation)
            .Select(g => new MesureHisto(g.Key, g.Key, g.Sum(d => d.Montant))).OrderByDescending(m => m.Valeur).ToList();
        var total = montants.Sum(m => m.Valeur);
        if (montants.Count < 3 || total <= 0) return null;
        string Part(MesureHisto m) => $"{Math.Round(m.Valeur * 100m / total, MidpointRounding.AwayFromZero)} % du total validé";
        return HistogrammeVue.Depuis("Montant validé par opération", "", montants, Format.Francs,
            v => (v / 1_000_000m).ToString("0.##", CultureInfo.GetCultureInfo("fr-FR")) + "\u00A0M",
            (_, m) => Part(m), plusPetitPas: 10_000, active: 0, premiere: Part(montants[0]));
    }

    public static VueEtatDuJour Erreur(ApiCoreException e, string reference, DateOnly jour, DateTimeOffset maintenant)
    {
        var (precedent, suivant) = Navigation(jour, Aujourdhui(maintenant));
        return new VueEtatDuJour
        {
            Jour = jour,
            Titre = "État du jour",
            SurTitre = "Comptabilité · " + DateLongue(jour),
            UrlPrecedent = precedent,
            UrlSuivant = suivant,
            Kpis = LibellesKpi.Select(l => new KpiEtatVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
            MessageErreur = VueHistorique.MessageErreurApi(e),
            ReferenceIncident = reference,
        };
    }

    // ---------- Export CSV ----------

    public static string NomFichierCsv(DateOnly jour) => $"etat-du-jour-{jour:yyyy-MM-dd}.csv";

    private static readonly string[] EnTetesCsv =
        ["Référence", "Compte", "Client", "Opération", "Montant (FCFA)", "Saisie par", "Saisie le", "Décision", "Décidé par", "Décidé le", "Motif"];

    /// <summary>Décision des espèces du guichet exécutées sous le seuil, sans décideur.</summary>
    public const string DecisionExecutee = "Exécutée sans validation";

    /// <summary>
    /// Une ligne par décision, puis une par espèce exécutée au guichet (colonne Décision « Exécutée sans validation », ni décideur
    /// ni motif), au format de <see cref="ExportCsv"/> ; montants sans séparateur de milliers.
    /// </summary>
    public static byte[] Csv(EtatDuJour e) => ExportCsv.Fichier(EnTetesCsv, e.Decisions.Select(d => new[]
    {
        d.Reference, d.Compte, d.Client, d.Operation, d.Montant.ToString("0", CultureInfo.InvariantCulture),
        d.SaisiePar, DateCsv(d.SaisieLe), d.Decision == DecisionTransaction.Rejeter ? "Rejetée" : "Validée",
        d.DecidePar, DateCsv(d.DecideLe), d.Motif,
    }).Concat((e.Especes?.Operations ?? []).OrderBy(o => o.SaisieLe).Select(o => new[]
    {
        o.Reference, o.Compte, o.Client, o.Operation, o.Montant.ToString("0", CultureInfo.InvariantCulture),
        o.SaisiePar, DateCsv(o.SaisieLe), DecisionExecutee, "", "", "",
    })));

    private static string DateCsv(DateTimeOffset d) => Format.EnAgence(d).ToString("dd'/'MM'/'yyyy HH\\:mm", CultureInfo.InvariantCulture);
}
