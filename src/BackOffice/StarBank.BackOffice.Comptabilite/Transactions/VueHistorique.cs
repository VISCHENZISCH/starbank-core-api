using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Comptabilite.ApiCore;

namespace StarBank.BackOffice.Comptabilite.Transactions;

public sealed record KpiHistoriqueVue(string Libelle, string Valeur, string Unite, string Sous, TendanceKpi Tendance);

public sealed record ChoixHistoriqueVue(string Valeur, string Libelle, bool Actif);

public sealed record LigneHistoriqueVue(
    Guid Id, string Reference, string Client, string Compte, string Operation, string Saisie, string Montant,
    string Decision, StatutPastille Pastille, string Par, string Motif, string HrefDetail);

/// <summary>Fenêtre de détail d'une décision : toutes les informations, motif complet.</summary>
public sealed record DetailHistoriqueVue(
    string Reference, string SurTitre, bool Rejet, string Client, string Compte, string Operation, string Montant,
    string Saisie, string Decision, string Motif);

/// <summary>Écran « Historique » de la comptabilité (pas de maquette : DESIGN.md et Mes clients), déjà mis en forme.</summary>
public sealed class VueHistorique
{
    public const string UrlBase = "/Comptabilite/Historique";
    public const int TaillePage = 10;
    public const int LongueurMaxRecherche = 100;

    public required PeriodeHistorique Periode { get; init; }
    public required FiltreDecisions Filtre { get; init; }
    public required string? Texte { get; init; }
    public IReadOnlyList<KpiHistoriqueVue> Kpis { get; init; } = [];
    public IReadOnlyList<ChoixHistoriqueVue> Periodes { get; init; } = [];
    public IReadOnlyList<ChoixHistoriqueVue> Filtres { get; init; } = [];
    public IReadOnlyList<LigneHistoriqueVue> Lignes { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public string TexteVide { get; init; } = string.Empty;
    public Pagination? Pagination { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    /// <summary>Adresse de la liste affichée (Réessayer, fermeture de la fenêtre de détail).</summary>
    public string Url => Adresse(Periode, Filtre, Texte, Pagination?.Page ?? 1);

    private static readonly (PeriodeHistorique Periode, string Code, string Libelle, string Sous)[] DefinitionsPeriodes =
    [
        (PeriodeHistorique.Aujourdhui, "jour", "Aujourd'hui", "aujourd'hui"),
        (PeriodeHistorique.SeptJours, "7j", "7 jours", "sur 7 jours"),
        (PeriodeHistorique.TrenteJours, "30j", "30 jours", "sur 30 jours"),
    ];

    private static readonly (FiltreDecisions Filtre, string Code, string Libelle)[] DefinitionsFiltres =
    [
        (FiltreDecisions.Toutes, "toutes", "Toutes"),
        (FiltreDecisions.Validees, "validees", "Validées"),
        (FiltreDecisions.Rejetees, "rejetees", "Rejetées"),
    ];

    private static readonly string[] LibellesKpi = ["DÉCISIONS", "VALIDÉES", "REJETÉES", "MONTANT VALIDÉ"];

    public const PeriodeHistorique PeriodeParDefaut = PeriodeHistorique.SeptJours;

    public static string Code(PeriodeHistorique p) => DefinitionsPeriodes.First(d => d.Periode == p).Code;
    public static string Code(FiltreDecisions f) => DefinitionsFiltres.First(d => d.Filtre == f).Code;

    /// <summary>Toute autre valeur donne 7 jours.</summary>
    public static PeriodeHistorique LirePeriode(string? code) =>
        DefinitionsPeriodes.FirstOrDefault(d => d.Code == code, DefinitionsPeriodes[1]).Periode;

    /// <summary>Toute autre valeur donne « Toutes ».</summary>
    public static FiltreDecisions LireFiltre(string? code) =>
        DefinitionsFiltres.FirstOrDefault(d => d.Code == code, DefinitionsFiltres[0]).Filtre;

    /// <summary>Recherche nettoyée : espaces retirés, 100 caractères au plus, null si vide.</summary>
    public static string? NettoyerRecherche(string? q)
    {
        var t = q?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > LongueurMaxRecherche ? t[..LongueurMaxRecherche].TrimEnd() : t;
    }

    /// <summary>« /Comptabilite/Historique?periode=30j&amp;decision=rejetees&amp;q=bello&amp;p=2 », sans les valeurs par défaut.</summary>
    public static string Adresse(PeriodeHistorique periode, FiltreDecisions filtre, string? texte, int page, Guid? detail = null)
    {
        var parametres = new List<string>();
        if (periode != PeriodeParDefaut) parametres.Add("periode=" + Code(periode));
        if (filtre != FiltreDecisions.Toutes) parametres.Add("decision=" + Code(filtre));
        if (!string.IsNullOrEmpty(texte)) parametres.Add("q=" + Uri.EscapeDataString(texte));
        if (page > 1) parametres.Add("p=" + page);
        if (detail is { } d) parametres.Add("detail=" + d);
        return parametres.Count == 0 ? UrlBase : UrlBase + "?" + string.Join('&', parametres);
    }

    private static IReadOnlyList<ChoixHistoriqueVue> PeriodesVue(PeriodeHistorique actif) =>
        DefinitionsPeriodes.Select(d => new ChoixHistoriqueVue(d.Code, d.Libelle, d.Periode == actif)).ToList();

    private static IReadOnlyList<ChoixHistoriqueVue> FiltresVue(FiltreDecisions actif) =>
        DefinitionsFiltres.Select(d => new ChoixHistoriqueVue(d.Code, d.Libelle, d.Filtre == actif)).ToList();

    private static string Sous(PeriodeHistorique p) => DefinitionsPeriodes.First(d => d.Periode == p).Sous;

    public static VueHistorique Depuis(PageHistorique h, PeriodeHistorique periode, FiltreDecisions filtre, string? texte, DateTimeOffset maintenant)
    {
        var r = h.Resume;
        var sous = Sous(periode);
        var premier = (h.Page - 1) * h.Taille + 1;
        var dernier = premier + h.Decisions.Count - 1;
        var restreint = filtre != FiltreDecisions.Toutes || texte is not null;

        return new VueHistorique
        {
            Periode = periode,
            Filtre = filtre,
            Texte = texte,
            Kpis =
            [
                new("DÉCISIONS", Format.Entier(r.Decisions), "", sous, TendanceKpi.Neutre),
                new("VALIDÉES", Format.Entier(r.Validees), "", Part(r.Validees, r.Decisions), TendanceKpi.Neutre),
                new("REJETÉES", Format.Entier(r.Rejetees), "", Part(r.Rejetees, r.Decisions), TendanceKpi.Neutre),
                new("MONTANT VALIDÉ", (r.MontantValide / 1_000_000m).ToString("0.0", Format.Nombres), " M FCFA", sous, TendanceKpi.Neutre),
            ],
            Periodes = PeriodesVue(periode),
            Filtres = FiltresVue(filtre),
            Lignes = h.Decisions.Select(d => Ligne(d, maintenant, Adresse(periode, filtre, texte, h.Page, d.Id))).ToList(),
            Decompte = h.Total switch
            {
                0 => "0 décision",
                _ => $"Affichage {premier} – {dernier} sur {Format.Entier(h.Total)} {(h.Total == 1 ? "décision" : "décisions")}"
                     + (restreint ? (h.Total == 1 ? " correspondante" : " correspondantes") : "")
            },
            TitreVide = restreint ? "Aucune décision ne correspond" : "Aucune décision sur cette période",
            TexteVide = restreint
                ? "Vérifiez la référence, le client ou l'employé, ou retirez un filtre."
                : "Les transactions validées ou rejetées apparaîtront ici, avec leur motif.",
            Pagination = h.Total == 0 ? null : new Pagination(h.Page, h.Taille, h.Total, n => Adresse(periode, filtre, texte, n)),
        };
    }

    /// <summary>« 81 % des décisions » ; « aucune décision » si le total est nul.</summary>
    public static string Part(int n, int total) =>
        total == 0 ? "aucune décision" : $"{Math.Round(100m * n / total, MidpointRounding.AwayFromZero).ToString("0", Format.Nombres)} % des décisions";

    public static VueHistorique Erreur(ApiCoreException e, string reference, PeriodeHistorique periode, FiltreDecisions filtre, string? texte) => new()
    {
        Periode = periode,
        Filtre = filtre,
        Texte = texte,
        Kpis = LibellesKpi.Select(l => new KpiHistoriqueVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        Periodes = PeriodesVue(periode),
        Filtres = FiltresVue(filtre),
        MessageErreur = MessageErreurApi(e),
        ReferenceIncident = reference,
    };

    public static string MessageErreurApi(ApiCoreException e) => e.EstIndisponible
        ? $"L'API Core ne répond pas ({e.CodeAffiche}). Aucune décision n'est perdue."
        : $"L'API Core a refusé la demande ({e.CodeAffiche}). Aucune décision n'est perdue.";

    private static (string Libelle, StatutPastille Pastille) Statut(DecisionTransaction d) =>
        d == DecisionTransaction.Rejeter ? ("Rejetée", StatutPastille.Erreur) : ("Validée", StatutPastille.Ok);

    public static LigneHistoriqueVue Ligne(DecisionPassee d, DateTimeOffset maintenant, string hrefDetail)
    {
        var (libelle, pastille) = Statut(d.Decision);
        return new LigneHistoriqueVue(d.Id, d.Reference, d.Client, d.Compte, d.Operation,
            $"Saisie par {d.SaisiePar}", Format.Francs(d.Montant), libelle, pastille,
            $"{d.DecidePar} · {Format.JourEtHeure(d.DecideLe, maintenant)}", d.Motif, hrefDetail);
    }

    public static DetailHistoriqueVue Detail(DecisionPassee d, DateTimeOffset maintenant)
    {
        var rejet = d.Decision == DecisionTransaction.Rejeter;
        return new DetailHistoriqueVue(d.Reference, rejet ? "Décision · rejetée" : "Décision · validée", rejet,
            d.Client, d.Compte, d.Operation, Format.Francs(d.Montant),
            $"{d.SaisiePar} · {Format.JourEtHeure(d.SaisieLe, maintenant)}",
            $"{(rejet ? "Rejetée" : "Validée")} par {d.DecidePar} · {Format.JourEtHeure(d.DecideLe, maintenant)}",
            d.Motif);
    }
}
