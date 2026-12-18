using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Comptabilite.ApiCore;

namespace StarBank.BackOffice.Comptabilite.Transactions;

public enum FiltreRapprochement { Toutes, AExpliquer, Rapprochees, Justifiees }

public sealed record LigneRapprochementVue(
    Guid Id, string ReferenceInterne, string ReferenceExterne, string Libelle, string DateValeur,
    string Banque, string Releve, string Ecart, bool EcartNegatif, string Statut, StatutPastille Pastille,
    string? Justification, string? HrefJustifier);

/// <summary>Fenêtre « Justifier l'écart » : la ligne et son écart, déjà mis en forme.</summary>
public sealed record FenetreJustificationVue(LigneRapprochementVue Ligne, string Nature);

/// <summary>Écran « Rapprochements » de la comptabilité (pas de maquette : DESIGN.md et Historique), déjà mis en forme.</summary>
public sealed class VueRapprochements
{
    public const string UrlBase = "/Comptabilite/Rapprochements";
    public const int LongueurMaxRecherche = 100;
    public const int MotifMin = 20;
    public const int MotifMax = 500;

    public required SourceReleve Source { get; init; }
    public required FiltreRapprochement Filtre { get; init; }
    public required string? Texte { get; init; }
    public string Releve { get; init; } = string.Empty;
    public IReadOnlyList<KpiHistoriqueVue> Kpis { get; init; } = [];
    public IReadOnlyList<ChoixHistoriqueVue> Sources { get; init; } = [];
    public IReadOnlyList<ChoixHistoriqueVue> Filtres { get; init; } = [];
    public IReadOnlyList<LigneRapprochementVue> Lignes { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public string TexteVide { get; init; } = string.Empty;
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    /// <summary>Adresse de la liste affichée (Réessayer, fermeture de la fenêtre, retour après justification).</summary>
    public string Url => Adresse(Source, Filtre, Texte);

    private static readonly (SourceReleve Source, string Code, string Libelle)[] DefinitionsSources =
    [
        (SourceReleve.Compensation, "compensation", "Compensation"),
        (SourceReleve.Correspondant, "correspondant", "Correspondant"),
    ];

    private static readonly (FiltreRapprochement Filtre, string Code, string Libelle)[] DefinitionsFiltres =
    [
        (FiltreRapprochement.Toutes, "toutes", "Toutes"),
        (FiltreRapprochement.AExpliquer, "ecarts", "Écarts à expliquer"),
        (FiltreRapprochement.Rapprochees, "rapprochees", "Rapprochées"),
        (FiltreRapprochement.Justifiees, "justifiees", "Justifiées"),
    ];

    private static readonly string[] LibellesKpi = ["LIGNES DU RELEVÉ", "RAPPROCHÉES", "À EXPLIQUER", "JUSTIFIÉES"];

    public static string Code(SourceReleve s) => DefinitionsSources.First(d => d.Source == s).Code;
    public static string Code(FiltreRapprochement f) => DefinitionsFiltres.First(d => d.Filtre == f).Code;

    /// <summary>Toute autre valeur donne la compensation.</summary>
    public static SourceReleve LireSource(string? code) => DefinitionsSources.FirstOrDefault(d => d.Code == code, DefinitionsSources[0]).Source;

    /// <summary>Toute autre valeur donne « Toutes ».</summary>
    public static FiltreRapprochement LireFiltre(string? code) => DefinitionsFiltres.FirstOrDefault(d => d.Code == code, DefinitionsFiltres[0]).Filtre;

    /// <summary>Recherche nettoyée : espaces retirés, 100 caractères au plus, null si vide.</summary>
    public static string? NettoyerRecherche(string? q) => VueHistorique.NettoyerRecherche(q);

    /// <summary>« /Comptabilite/Rapprochements?source=correspondant&amp;statut=ecarts&amp;q=… », sans les valeurs par défaut.</summary>
    public static string Adresse(SourceReleve source, FiltreRapprochement filtre, string? texte, Guid? justifier = null)
    {
        var parametres = new List<string>();
        if (source != SourceReleve.Compensation) parametres.Add("source=" + Code(source));
        if (filtre != FiltreRapprochement.Toutes) parametres.Add("statut=" + Code(filtre));
        if (!string.IsNullOrEmpty(texte)) parametres.Add("q=" + Uri.EscapeDataString(texte));
        if (justifier is { } j) parametres.Add("justifier=" + j);
        return parametres.Count == 0 ? UrlBase : UrlBase + "?" + string.Join('&', parametres);
    }

    /// <summary>« +1 250 000 F », « −18 500 F » ; « — » si le côté est absent.</summary>
    public static string Signe(decimal? montant) => montant switch
    {
        null => "—",
        < 0 => "−" + Format.Francs(-montant.Value),
        var m => "+" + Format.Francs(m.Value),
    };

    public static (string Libelle, StatutPastille Pastille) Statut(StatutRapprochement s) => s switch
    {
        StatutRapprochement.Rapprochee => ("Rapprochée", StatutPastille.Ok),
        StatutRapprochement.EcartMontant => ("Écart de montant", StatutPastille.Attente),
        StatutRapprochement.AbsenteDuReleve => ("Absente du relevé", StatutPastille.Attente),
        StatutRapprochement.AbsenteDesEcritures => ("Absente des écritures", StatutPastille.Attente),
        _ => ("Justifiée", StatutPastille.Info),
    };

    /// <summary>Ce que le comptable doit expliquer, selon l'écart d'origine.</summary>
    public static string Nature(StatutRapprochement s) => s switch
    {
        StatutRapprochement.AbsenteDuReleve => "L'écriture de la banque n'apparaît pas sur le relevé : dites pourquoi (remise tardive, rejet attendu…).",
        StatutRapprochement.AbsenteDesEcritures => "La ligne du relevé n'a pas d'écriture dans la banque : dites à quoi elle correspond (frais, commission…).",
        _ => "Les deux montants diffèrent : dites d'où vient l'écart (frais prélevés, erreur de saisie…).",
    };

    private static bool Garder(LigneRapprochement l, FiltreRapprochement f) => f switch
    {
        FiltreRapprochement.AExpliquer => l.AExpliquer,
        FiltreRapprochement.Rapprochees => l.Statut == StatutRapprochement.Rapprochee,
        FiltreRapprochement.Justifiees => l.Statut == StatutRapprochement.Justifiee,
        _ => true,
    };

    private static bool Contient(string? source, string texte) =>
        source is not null && CultureInfo.InvariantCulture.CompareInfo.IndexOf(source, texte, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    public static LigneRapprochementVue Ligne(LigneRapprochement l, DateTimeOffset maintenant, string? hrefJustifier)
    {
        var (statut, pastille) = Statut(l.Statut);
        var justification = l.Statut == StatutRapprochement.Justifiee && l.JustifieLe is { } le
            ? $"{l.JustifiePar} · {Format.JourEtHeure(le, maintenant)} · {l.Motif}"
            : null;
        return new LigneRapprochementVue(l.Id, l.ReferenceInterne ?? "—", l.ReferenceExterne ?? "—", l.Libelle,
            "Valeur " + l.DateValeur.ToString("dd'/'MM", CultureInfo.InvariantCulture),
            Signe(l.MontantBanque), Signe(l.MontantReleve), l.Ecart == 0 ? "—" : Signe(l.Ecart), l.Ecart < 0,
            statut, pastille, justification, l.AExpliquer ? hrefJustifier : null);
    }

    /// <summary>« 81 % des lignes » ; « aucune ligne » si le total est nul.</summary>
    public static string Part(int n, int total) =>
        total == 0 ? "aucune ligne" : $"{Math.Round(100m * n / total, MidpointRounding.AwayFromZero).ToString("0", Format.Nombres)} % des lignes";

    public static VueRapprochements Depuis(ReleveRapproche r, FiltreRapprochement filtre, string? texte, DateTimeOffset maintenant)
    {
        var aExpliquer = r.Lignes.Where(l => l.AExpliquer).ToList();
        var rapprochees = r.Lignes.Count(l => l.Statut == StatutRapprochement.Rapprochee);
        var justifiees = r.Lignes.Count(l => l.Statut == StatutRapprochement.Justifiee);
        var restreint = filtre != FiltreRapprochement.Toutes || texte is not null;
        var lignes = r.Lignes
            .Where(l => Garder(l, filtre))
            .Where(l => texte is null || Contient(l.ReferenceInterne, texte) || Contient(l.ReferenceExterne, texte) || Contient(l.Libelle, texte))
            .Select(l => Ligne(l, maintenant, Adresse(r.Source, filtre, texte, l.Id)))
            .ToList();
        var ecartNet = aExpliquer.Sum(l => l.Ecart);

        return new VueRapprochements
        {
            Source = r.Source,
            Filtre = filtre,
            Texte = texte,
            Releve = $"{r.Correspondant} · relevé {r.ReferenceReleve} du {VueEtatDuJour.DateLongue(r.DateReleve)}, reçu {Format.JourEtHeure(r.RecuLe, maintenant).ToLowerInvariant().Replace(" · ", " à ")}.",
            Kpis =
            [
                new("LIGNES DU RELEVÉ", Format.Entier(r.Lignes.Count), "", "relevé du " + r.DateReleve.ToString("dd'/'MM", CultureInfo.InvariantCulture), TendanceKpi.Neutre),
                new("RAPPROCHÉES", Format.Entier(rapprochees), "", Part(rapprochees, r.Lignes.Count), TendanceKpi.Neutre),
                new("À EXPLIQUER", Format.Entier(aExpliquer.Count), "",
                    aExpliquer.Count == 0 ? "aucun écart" : "écart net " + Signe(ecartNet),
                    aExpliquer.Count > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("JUSTIFIÉES", Format.Entier(justifiees), "", justifiees == 0 ? "aucune justification" : "motif enregistré", TendanceKpi.Neutre),
            ],
            Sources = DefinitionsSources.Select(d => new ChoixHistoriqueVue(d.Code, d.Libelle, d.Source == r.Source)).ToList(),
            Filtres = DefinitionsFiltres.Select(d => new ChoixHistoriqueVue(d.Code, d.Libelle, d.Filtre == filtre)).ToList(),
            Lignes = lignes,
            Decompte = lignes.Count switch
            {
                0 => "0 ligne",
                1 => "1 ligne" + (restreint ? " correspondante" : ""),
                var n => $"{n} lignes" + (restreint ? " correspondantes" : ""),
            } + $" · solde banque {Signe(r.SoldeBanque)} · solde relevé {Signe(r.SoldeReleve)}",
            TitreVide = r.Lignes.Count == 0 ? "Aucun relevé reçu" : filtre == FiltreRapprochement.AExpliquer && texte is null ? "Aucun écart à expliquer" : "Aucune ligne ne correspond",
            TexteVide = r.Lignes.Count == 0
                ? "Le relevé de cette source n'est pas encore arrivé : les lignes apparaîtront dès sa réception."
                : filtre == FiltreRapprochement.AExpliquer && texte is null
                    ? "Toutes les lignes du relevé sont rapprochées ou justifiées."
                    : "Vérifiez la référence ou le libellé, ou retirez un filtre.",
        };
    }

    public static VueRapprochements Erreur(ApiCoreException e, string reference, SourceReleve source, FiltreRapprochement filtre, string? texte) => new()
    {
        Source = source,
        Filtre = filtre,
        Texte = texte,
        Kpis = LibellesKpi.Select(l => new KpiHistoriqueVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        Sources = DefinitionsSources.Select(d => new ChoixHistoriqueVue(d.Code, d.Libelle, d.Source == source)).ToList(),
        Filtres = DefinitionsFiltres.Select(d => new ChoixHistoriqueVue(d.Code, d.Libelle, d.Filtre == filtre)).ToList(),
        MessageErreur = e.EstIndisponible
            ? $"L'API Core ne répond pas ({e.CodeAffiche}). Aucune justification n'est perdue."
            : $"L'API Core a refusé la demande ({e.CodeAffiche}). Aucune justification n'est perdue.",
        ReferenceIncident = reference,
    };

    /// <summary>Notification après une justification.</summary>
    public static string Toast(LigneRapprochementVue l) =>
        $"Écart {(l.ReferenceExterne != "—" ? l.ReferenceExterne : l.ReferenceInterne)} justifié · motif enregistré dans le journal d'audit";
}
