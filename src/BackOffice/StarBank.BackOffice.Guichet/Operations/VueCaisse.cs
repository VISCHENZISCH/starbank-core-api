using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Guichet.ApiCore;

namespace StarBank.BackOffice.Guichet.Operations;

public sealed record KpiGuichetVue(string Libelle, string Valeur, string Unite, string Sous, TendanceKpi Tendance);

/// <param name="Montant">Signé : « +150 000 F » pour un dépôt, « −200 000 F » pour un retrait.</param>
/// <param name="Detail">Motif saisi, ou motif du rejet de la comptabilité.</param>
public sealed record LigneOperationVue(
    string Reference, string Heure, string Compte, string Titulaire, string Libelle, string Montant, bool Credit,
    string Statut, StatutPastille Pastille, string? Detail);

/// <summary>Une ligne du calcul des espèces attendues en caisse.</summary>
public sealed record LigneEspecesVue(string Libelle, string Montant, string? Note = null);

public sealed record FiltreJournalVue(string Libelle, string Url, bool Actif);

public enum FiltreJournal { Toutes, Executees, EnAttente, Rejetees }

/// <summary>Caisse du jour et journal du guichetier (pas de maquette : DESIGN.md et État du jour), déjà mis en forme.</summary>
public sealed class VueCaisse
{
    public string SurTitre { get; init; } = string.Empty;
    public string SousTitre { get; init; } = string.Empty;
    public IReadOnlyList<KpiGuichetVue> Kpis { get; init; } = [];
    public IReadOnlyList<LigneOperationVue> Lignes { get; init; } = [];
    public IReadOnlyList<LigneEspecesVue> Especes { get; init; } = [];
    public LigneEspecesVue? EspecesAttendues { get; init; }
    public IReadOnlyList<FiltreJournalVue> Filtres { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public string TexteVide { get; init; } = string.Empty;
    public bool AucuneOperation { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    /// <summary>Lignes montrées sur la page Caisse (les plus récentes).</summary>
    public const int DernieresOperations = 5;

    private static readonly string[] LibellesKpi = ["OPÉRATIONS", "ENTRÉES", "SORTIES", "EN ATTENTE"];

    private static readonly (FiltreJournal Filtre, string Code, string Libelle)[] DefinitionsFiltres =
    [
        (FiltreJournal.Toutes, "toutes", "Toutes"),
        (FiltreJournal.Executees, "executees", "Exécutées"),
        (FiltreJournal.EnAttente, "attente", "En attente"),
        (FiltreJournal.Rejetees, "rejetees", "Rejetées"),
    ];

    /// <summary>Toute autre valeur donne « Toutes ».</summary>
    public static FiltreJournal LireFiltre(string? code) =>
        DefinitionsFiltres.FirstOrDefault(d => d.Code == code, DefinitionsFiltres[0]).Filtre;

    public static string AdresseJournal(FiltreJournal f) =>
        f == FiltreJournal.Toutes ? LiensGuichet.Journal : $"{LiensGuichet.Journal}?statut={DefinitionsFiltres.First(d => d.Filtre == f).Code}";

    // ---------- Libellés communs ----------

    public static string LibelleOperation(SensGuichet s) => s == SensGuichet.Retrait ? "Retrait d'espèces" : "Dépôt d'espèces";

    public static string LibelleType(TypeCompteGuichet t) => t switch
    {
        TypeCompteGuichet.Epargne => "Épargne",
        TypeCompteGuichet.Professionnel => "Professionnel",
        _ => "Courant"
    };

    public static (string Libelle, StatutPastille Pastille) Statut(StatutOperationGuichet s) => s switch
    {
        StatutOperationGuichet.EnAttente => ("En attente", StatutPastille.Attente),
        StatutOperationGuichet.Validee => ("Validée", StatutPastille.Ok),
        StatutOperationGuichet.Rejetee => ("Rejetée", StatutPastille.Erreur),
        _ => ("Exécutée", StatutPastille.Ok)
    };

    /// <summary>« +150 000 F », « −200 000 F » (vrai signe moins).</summary>
    public static string MontantSigne(SensGuichet s, decimal montant) => (s == SensGuichet.Retrait ? "−" : "+") + Format.Francs(montant);

    public static string Nombre(int n, string mot) => $"{n} {mot}{(n > 1 ? "s" : "")}";

    /// <summary>« jeudi 17 décembre 2026 ».</summary>
    public static string DateLongue(DateOnly jour) =>
        $"{CultureInfo.GetCultureInfo("fr-FR").DateTimeFormat.GetDayName(jour.DayOfWeek)} {jour.Day} {Format.Mois[jour.Month - 1]} {jour.Year}";

    public static string MessageErreurApi(ApiCoreException e) => e.EstIndisponible
        ? $"L'API Core ne répond pas ({e.CodeAffiche}). Aucune opération n'est perdue : ne refaites pas une opération déjà confirmée."
        : $"L'API Core a refusé la demande ({e.CodeAffiche}). Aucune opération n'est perdue.";

    public static LigneOperationVue Ligne(OperationGuichet o)
    {
        var (statut, pastille) = Statut(o.Statut);
        return new LigneOperationVue(o.Reference, Format.EnAgence(o.SaisieLe).ToString("HH\\:mm", CultureInfo.InvariantCulture),
            o.Compte, o.Titulaire, LibelleOperation(o.Sens), MontantSigne(o.Sens, o.Montant), o.Sens == SensGuichet.Depot,
            statut, pastille, o.Statut == StatutOperationGuichet.Rejetee ? "Rejet : " + o.MotifRejet : o.Motif);
    }

    private static bool Encaissee(OperationGuichet o) => o.Statut is StatutOperationGuichet.Executee or StatutOperationGuichet.Validee;

    // ---------- Construction ----------

    /// <param name="filtre">Journal : filtre de statut ; page Caisse : null (les dernières opérations seulement).</param>
    public static VueCaisse Depuis(CaisseDuJour c, DateTimeOffset maintenant, FiltreJournal? filtre)
    {
        var ops = c.Operations;
        var depots = ops.Where(o => o.Sens == SensGuichet.Depot && Encaissee(o)).ToList();
        var retraits = ops.Where(o => o.Sens == SensGuichet.Retrait && Encaissee(o)).ToList();
        var attente = ops.Where(o => o.Statut == StatutOperationGuichet.EnAttente).ToList();
        var depotsAttente = attente.Where(o => o.Sens == SensGuichet.Depot).Sum(o => o.Montant);
        var retraitsAttente = attente.Where(o => o.Sens == SensGuichet.Retrait).Sum(o => o.Montant);
        var entrees = depots.Sum(o => o.Montant);
        var sorties = retraits.Sum(o => o.Montant);
        var heure = Format.EnAgence(maintenant).ToString("HH\\:mm", CultureInfo.InvariantCulture);

        var selection = filtre switch
        {
            null => ops.Take(DernieresOperations),
            FiltreJournal.Executees => ops.Where(Encaissee),
            FiltreJournal.EnAttente => ops.Where(o => o.Statut == StatutOperationGuichet.EnAttente),
            FiltreJournal.Rejetees => ops.Where(o => o.Statut == StatutOperationGuichet.Rejetee),
            _ => ops,
        };
        var lignes = selection.Select(Ligne).ToList();
        var restreint = filtre is not null and not FiltreJournal.Toutes;

        return new VueCaisse
        {
            SurTitre = "GUICHET · " + DateLongue(c.Jour).ToUpperInvariant(),
            SousTitre = $"Arrêtée à {heure} · fonds d'ouverture de {Format.Francs(c.FondsOuverture)}.",
            Kpis =
            [
                new("OPÉRATIONS", Format.Entier(ops.Count), "",
                    ops.Count == 0 ? "aucune opération" : $"{Nombre(depots.Count + retraits.Count, "exécutée")} · {Nombre(ops.Count(o => o.Statut == StatutOperationGuichet.Rejetee), "rejetée")}",
                    TendanceKpi.Neutre),
                new("ENTRÉES", Format.Francs(entrees)[..^2], " F", depots.Count == 0 ? "aucun dépôt" : Nombre(depots.Count, "dépôt"), TendanceKpi.Neutre),
                new("SORTIES", Format.Francs(sorties)[..^2], " F", retraits.Count == 0 ? "aucun retrait" : Nombre(retraits.Count, "retrait"), TendanceKpi.Neutre),
                new("EN ATTENTE", Format.Entier(attente.Count), "",
                    attente.Count == 0 ? "rien à valider" : $"{Format.Francs(attente.Sum(o => o.Montant))} à valider",
                    attente.Count > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            Lignes = lignes,
            Especes =
            [
                new("Fonds d'ouverture", Format.Francs(c.FondsOuverture)),
                new("Dépôts exécutés", "+" + Format.Francs(entrees)),
                new("Retraits payés", "−" + Format.Francs(sorties)),
                new("Dépôts en attente", "+" + Format.Francs(depotsAttente), "espèces reçues, compte pas encore crédité"),
            ],
            EspecesAttendues = new("Espèces attendues en caisse", Format.Francs(c.FondsOuverture + entrees - sorties + depotsAttente),
                retraitsAttente > 0 ? $"Retraits en attente : {Format.Francs(retraitsAttente)} à ne payer qu'après validation." : null),
            Filtres = DefinitionsFiltres.Select(d => new FiltreJournalVue(d.Libelle, AdresseJournal(d.Filtre), d.Filtre == (filtre ?? FiltreJournal.Toutes))).ToList(),
            Decompte = lignes.Count == 0 ? "0 opération"
                : $"{Nombre(lignes.Count, "opération")}{(restreint ? "" : $" · entrées {Format.Francs(entrees)} · sorties {Format.Francs(sorties)}")}",
            TitreVide = restreint ? "Aucune opération avec ce statut" : "Aucune opération aujourd'hui",
            TexteVide = restreint
                ? "Choisissez un autre statut pour voir le reste de la journée."
                : "Les dépôts et retraits que vous saisissez apparaîtront ici, avec leur statut.",
            AucuneOperation = ops.Count == 0,
        };
    }

    public static VueCaisse Erreur(ApiCoreException e, string reference, DateOnly jour, FiltreJournal? filtre) => new()
    {
        SurTitre = "GUICHET · " + DateLongue(jour).ToUpperInvariant(),
        Kpis = LibellesKpi.Select(l => new KpiGuichetVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        Filtres = DefinitionsFiltres.Select(d => new FiltreJournalVue(d.Libelle, AdresseJournal(d.Filtre), d.Filtre == (filtre ?? FiltreJournal.Toutes))).ToList(),
        MessageErreur = MessageErreurApi(e),
        ReferenceIncident = reference,
    };
}
