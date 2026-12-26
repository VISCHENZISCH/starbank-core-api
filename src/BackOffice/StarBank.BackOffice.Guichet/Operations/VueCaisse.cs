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

/// <summary>Opération décidée par la comptabilité après la clôture : listée à part, elle ne change pas l'écart figé.</summary>
public sealed record LigneApresClotureVue(
    string Reference, string HeureDecision, string Compte, string Titulaire, string Libelle, string Montant, bool Credit,
    string Statut, StatutPastille Pastille);

/// <summary>Récapitulatif d'une caisse clôturée : espèces comptées, attendues et écart.</summary>
public sealed record RecapClotureVue(string Heure, string Comptees, string Attendues, string Ecart, string Libelle, StatutPastille Pastille);

/// <param name="Jour">yyyy-MM-dd, renvoyé par le formulaire.</param>
public sealed record AncienneCaisseVue(string Jour, string Date, string Attendues);

public sealed record FiltreJournalVue(string Libelle, string Url, bool Actif);

public enum FiltreJournal { Toutes, Executees, EnAttente, Rejetees }

/// <summary>Caisse du jour et journal du guichetier, déjà mis en forme.</summary>
public sealed class VueCaisse
{
    public string SurTitre { get; init; } = string.Empty;
    public string SousTitre { get; init; } = string.Empty;
    public IReadOnlyList<KpiGuichetVue> Kpis { get; init; } = [];
    public IReadOnlyList<LigneOperationVue> Lignes { get; init; } = [];
    public IReadOnlyList<LigneEspecesVue> Especes { get; init; } = [];
    public LigneEspecesVue? EspecesAttendues { get; init; }

    /// <summary>Espèces en caisse après chaque type de mouvement, du fonds d'ouverture au montant attendu ; nul si la caisse n'est pas ouverte.</summary>
    public HistogrammeVue? Mouvements { get; init; }
    public IReadOnlyList<FiltreJournalVue> Filtres { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public string TexteVide { get; init; } = string.Empty;
    public bool AucuneOperation { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }
    public StatutCaisse Etat { get; init; } = StatutCaisse.NonOuverte;

    /// <summary>Espèces attendues en caisse, en nombre : sert au formulaire de clôture et à l'écart.</summary>
    public decimal EspecesAttenduesMontant { get; init; }

    /// <summary>Renseigné quand la caisse est clôturée.</summary>
    public RecapClotureVue? Cloture { get; init; }

    /// <summary>Opérations validées ou rejetées après la clôture (caisse clôturée seulement).</summary>
    public IReadOnlyList<LigneApresClotureVue> ApresCloture { get; init; } = [];

    public bool EnErreur => MessageErreur is not null;
    /// <summary>Caisse d'un jour passé restée ouverte : à clôturer avant d'ouvrir celle du jour.</summary>
    public AncienneCaisseVue? Ancienne { get; init; }

    public bool PeutOuvrir => !EnErreur && Etat == StatutCaisse.NonOuverte && Ancienne is null;
    public bool PeutCloturer => !EnErreur && Etat == StatutCaisse.Ouverte;
    public bool Ouverte => Etat == StatutCaisse.Ouverte;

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

    // ---------- Ouverture et clôture ----------

    /// <summary>Fonds saisi, de 0 à <see cref="ReglesGuichet.FondsMaximum"/> ; sinon le message d'erreur du champ.</summary>
    public static (decimal? Fonds, string? Erreur) LireFonds(string? saisie)
    {
        var f = VueOperation.LireMontant(saisie);
        if (f is null) return (null, "Saisissez le fonds d'ouverture en francs, sans décimales (0 si la caisse démarre à vide).");
        if (f > ReglesGuichet.FondsMaximum) return (null, $"Le fonds d'ouverture ne peut pas dépasser {Format.Francs(ReglesGuichet.FondsMaximum)}.");
        return (f, null);
    }

    /// <summary>Espèces comptées à la clôture, en francs sans décimales (0 permis) ; sinon le message d'erreur du champ.</summary>
    public static (decimal? Especes, string? Erreur) LireEspecesComptees(string? saisie) =>
        VueOperation.LireMontant(saisie) is { } e
            ? (e, null)
            : (null, "Saisissez le montant des espèces comptées, en francs et sans décimales (0 si la caisse est vide).");

    /// <summary>Écart de caisse : comptées moins attendues. Un manquant est une anomalie, un excédent à justifier.</summary>
    public static (string Libelle, StatutPastille Pastille) Ecart(decimal comptees, decimal attendues) =>
        (comptees - attendues) switch
        {
            0 => ("Aucun écart", StatutPastille.Ok),
            var e when e > 0 => ($"Excédent de {Format.Francs(e)}", StatutPastille.Attente),
            var e => ($"Manquant de {Format.Francs(-e)}", StatutPastille.Erreur),
        };

    /// <summary>Motif d'une clôture tardive ; sinon le message d'erreur du champ.</summary>
    public static (string? Motif, string? Erreur) LireMotif(string? saisie)
    {
        var m = (saisie ?? "").Trim();
        return m.Length is >= ReglesGuichet.MotifMin and <= ReglesGuichet.MotifMax
            ? (m, null)
            : (null, $"Expliquez l'oubli en {ReglesGuichet.MotifMin} à {ReglesGuichet.MotifMax} caractères.");
    }

    /// <summary>Message de confirmation affiché après l'ouverture ou la clôture.</summary>
    public static string MessageOuverture(CaisseDuJour c) => $"Caisse ouverte avec un fonds de {Format.Francs(c.FondsOuverture)} · enregistré dans le journal d'audit";

    public static string MessageCloture(decimal comptees, decimal attendues) =>
        $"Caisse clôturée · {Format.Francs(comptees)} comptés · {Format.EnPhrase(Ecart(comptees, attendues).Libelle)}";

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

    /// <summary>Fonds + dépôts encaissés (exécutés ou validés) − retraits payés + dépôts en attente (espèces reçues, compte pas encore crédité).</summary>
    public static decimal CalculerEspecesAttendues(decimal fonds, IEnumerable<OperationGuichet> operations)
    {
        var ops = operations.ToList();
        return fonds
            + ops.Where(o => o.Sens == SensGuichet.Depot && (Encaissee(o) || o.Statut == StatutOperationGuichet.EnAttente)).Sum(o => o.Montant)
            - ops.Where(o => o.Sens == SensGuichet.Retrait && Encaissee(o)).Sum(o => o.Montant);
    }

    /// <summary>Décidées (validées ou rejetées) après la clôture, les plus récentes d'abord.</summary>
    private static List<LigneApresClotureVue> DecideesApresCloture(CaisseDuJour c) =>
        c.ClotureeLe is not { } cloture ? [] :
        c.Operations
            .Where(o => o.Statut is StatutOperationGuichet.Validee or StatutOperationGuichet.Rejetee && o.DecideLe is { } d && d > cloture)
            .OrderByDescending(o => o.DecideLe)
            .Select(o =>
            {
                var (statut, pastille) = Statut(o.Statut);
                return new LigneApresClotureVue(o.Reference, Format.EnAgence(o.DecideLe!.Value).ToString("HH\\:mm", CultureInfo.InvariantCulture),
                    o.Compte, o.Titulaire, LibelleOperation(o.Sens), MontantSigne(o.Sens, o.Montant), o.Sens == SensGuichet.Depot, statut, pastille);
            })
            .ToList();

    // ---------- Construction ----------

    /// <param name="filtre">Journal : filtre de statut ; page Caisse : null (les dernières opérations seulement).</param>
    /// <param name="ancienne">Caisse oubliée d'un jour passé, lue à part (page Caisse).</param>
    public static VueCaisse Depuis(CaisseDuJour c, DateTimeOffset maintenant, FiltreJournal? filtre, CaisseDuJour? ancienne = null)
    {
        var ops = c.Operations;
        var depots = ops.Where(o => o.Sens == SensGuichet.Depot && Encaissee(o)).ToList();
        var retraits = ops.Where(o => o.Sens == SensGuichet.Retrait && Encaissee(o)).ToList();
        var attente = ops.Where(o => o.Statut == StatutOperationGuichet.EnAttente).ToList();
        var depotsAttente = attente.Where(o => o.Sens == SensGuichet.Depot).Sum(o => o.Montant);
        var retraitsAttente = attente.Where(o => o.Sens == SensGuichet.Retrait).Sum(o => o.Montant);
        var entrees = depots.Sum(o => o.Montant);
        var sorties = retraits.Sum(o => o.Montant);
        // Retraits validés et dépôts rejetés d'un jour précédent : les espèces sont sorties de cette caisse-ci.
        var reglements = c.Reglements ?? [];
        var regles = reglements.Sum(o => o.Montant);
        var heure = Format.EnAgence(maintenant).ToString("HH\\:mm", CultureInfo.InvariantCulture);
        var ouverte = c.Statut != StatutCaisse.NonOuverte;
        // Caisse clôturée : l'écart est celui figé par l'API à la clôture, quoi que la comptabilité décide ensuite.
        var figee = c.Statut == StatutCaisse.Cloturee ? c.EspecesAttenduesCloture : null;
        var attendues = figee ?? c.EspecesAttendues ?? c.FondsOuverture + entrees - sorties + depotsAttente - regles;
        string Heure(DateTimeOffset? d) => d is { } x ? Format.EnAgence(x).ToString("HH\\:mm", CultureInfo.InvariantCulture) : heure;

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
            SurTitre = "Guichet · " + DateLongue(c.Jour),
            Etat = c.Statut,
            Ancienne = ancienne is null ? null : new(ancienne.Jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), DateLongue(ancienne.Jour),
                Format.Francs(ancienne.EspecesAttendues ?? CalculerEspecesAttendues(ancienne.FondsOuverture, ancienne.Operations))),
            EspecesAttenduesMontant = attendues,
            ApresCloture = DecideesApresCloture(c),
            Cloture = c.Statut == StatutCaisse.Cloturee && c.EspecesComptees is { } comptees
                ? RecapCloture(Heure(c.ClotureeLe), comptees, attendues)
                : null,
            SousTitre = c.Statut switch
            {
                StatutCaisse.NonOuverte when ancienne is not null => "Caisse non ouverte : clôturez d'abord la caisse oubliée.",
                StatutCaisse.NonOuverte => "Caisse non ouverte : ouvrez-la avec votre fonds d'ouverture avant la première opération.",
                StatutCaisse.Cloturee => $"Caisse clôturée à {Heure(c.ClotureeLe)} · aucune nouvelle opération aujourd'hui.",
                _ => $"Arrêtée à {heure} · ouverte à {Heure(c.OuverteLe)} avec un fonds de {Format.Francs(c.FondsOuverture)}.",
            },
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
            Mouvements = c.Statut != StatutCaisse.Ouverte ? null : HistogrammeVue.Depuis("Espèces en caisse, mouvement par mouvement", "",
                [
                    new("Fonds", "Fonds d'ouverture", c.FondsOuverture),
                    new("Après dépôts", "Après les dépôts exécutés", c.FondsOuverture + entrees),
                    new("Après retraits", "Après les retraits payés", c.FondsOuverture + entrees - sorties),
                    .. regles == 0 ? Array.Empty<MesureHisto>() : [new("Jours passés", "Après le règlement d'opérations des jours précédents", c.FondsOuverture + entrees - sorties - regles)],
                    new("Attendu", "Avec les dépôts en attente", attendues),
                ],
                Format.Francs, v => (v / 1_000_000m).ToString("0.##", CultureInfo.GetCultureInfo("fr-FR")) + "\u00A0M",
                (avant, apres) => MontantSigne(apres.Valeur < avant.Valeur ? SensGuichet.Retrait : SensGuichet.Depot, Math.Abs(apres.Valeur - avant.Valeur)), plusPetitPas: 10_000),
            Especes = !ouverte || figee is not null ? [] :
            [
                new("Fonds d'ouverture", Format.Francs(c.FondsOuverture)),
                new("Dépôts exécutés", "+" + Format.Francs(entrees)),
                new("Retraits payés", "−" + Format.Francs(sorties)),
                new("Dépôts en attente", "+" + Format.Francs(depotsAttente), "espèces reçues, compte pas encore crédité"),
                .. regles == 0 ? Array.Empty<LigneEspecesVue>() :
                    [new LigneEspecesVue("Opérations des jours précédents", "−" + Format.Francs(regles),
                        "retraits validés à payer et dépôts rejetés à rendre : " + string.Join(", ", reglements.Select(o => o.Reference)))],
            ],
            EspecesAttendues = !ouverte ? null : figee is not null
                ? new("Espèces attendues à la clôture", Format.Francs(attendues), "Figées à la clôture : les décisions de la comptabilité qui suivent ne changent pas l'écart.")
                : new("Espèces attendues en caisse", Format.Francs(attendues),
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

    private static RecapClotureVue RecapCloture(string heure, decimal comptees, decimal attendues)
    {
        var (libelle, pastille) = Ecart(comptees, attendues);
        var ecart = comptees - attendues;
        return new RecapClotureVue(heure, Format.Francs(comptees), Format.Francs(attendues),
            ecart == 0 ? Format.Francs(0) : (ecart > 0 ? "+" : "−") + Format.Francs(Math.Abs(ecart)), libelle, pastille);
    }

    public static VueCaisse Erreur(ApiCoreException e, string reference, DateOnly jour, FiltreJournal? filtre) => new()
    {
        SurTitre = "Guichet · " + DateLongue(jour),
        Kpis = LibellesKpi.Select(l => new KpiGuichetVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        Filtres = DefinitionsFiltres.Select(d => new FiltreJournalVue(d.Libelle, AdresseJournal(d.Filtre), d.Filtre == (filtre ?? FiltreJournal.Toutes))).ToList(),
        MessageErreur = MessageErreurApi(e),
        ReferenceIncident = reference,
    };
}
