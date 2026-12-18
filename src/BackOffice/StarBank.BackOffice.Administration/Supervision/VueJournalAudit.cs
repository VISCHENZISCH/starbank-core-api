using System.Globalization;
using System.Text;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Journal;

namespace StarBank.BackOffice.Administration.Supervision;

public sealed record ChoixAuditVue(string Valeur, string Libelle, bool Actif);

public sealed record LigneAuditVue(string Horodatage, string Qui, string Libelle, string Action, string Ressource, string Adresse, string Resultat, StatutPastille Pastille, bool Sensible);

/// <summary>Journal d'audit : période, filtre, recherche, pagination serveur et export CSV, déjà mis en forme.</summary>
public sealed class VueJournalAudit
{
    public const string UrlBase = LiensAdministration.Journal;
    public const int TaillePage = 20;
    public const int LongueurMaxRecherche = 100;

    public PeriodeAudit Periode { get; init; }
    public FiltreAudit Filtre { get; init; }
    public string? Texte { get; init; }
    public string SousTitre { get; init; } = string.Empty;
    public IReadOnlyList<ChoixAuditVue> Periodes { get; init; } = [];
    public IReadOnlyList<ChoixAuditVue> Filtres { get; init; } = [];
    public IReadOnlyList<KpiAdminVue> Kpis { get; init; } = [];
    public IReadOnlyList<LigneAuditVue> Lignes { get; init; } = [];
    public Pagination? Pagination { get; init; }
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public string TexteVide { get; init; } = string.Empty;
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;
    public string Url => Adresse(Periode, Filtre, Texte, Pagination?.Page ?? 1);
    public string UrlCsv => Adresse(Periode, Filtre, Texte, 1, csv: true);

    private static readonly (PeriodeAudit Periode, string Code, string Libelle)[] DefinitionsPeriodes =
        [(PeriodeAudit.Aujourdhui, "jour", "Aujourd'hui"), (PeriodeAudit.SeptJours, "7j", "7 jours"), (PeriodeAudit.TrenteJours, "30j", "30 jours")];

    private static readonly (FiltreAudit Filtre, string Code, string Libelle)[] DefinitionsFiltres =
        [(FiltreAudit.Tous, "tous", "Tous"), (FiltreAudit.Sensibles, "sensibles", "Actions sensibles"), (FiltreAudit.Refuses, "refus", "Refus et erreurs")];

    private static readonly string[] LibellesKpi = ["ÉVÉNEMENTS", "ACTIONS SENSIBLES", "REFUS ET ERREURS", "EMPLOYÉS"];

    public static string Code(PeriodeAudit p) => DefinitionsPeriodes.First(d => d.Periode == p).Code;
    public static string Code(FiltreAudit f) => DefinitionsFiltres.First(d => d.Filtre == f).Code;
    public static PeriodeAudit LirePeriode(string? code) => DefinitionsPeriodes.FirstOrDefault(d => d.Code == code, DefinitionsPeriodes[1]).Periode;
    public static FiltreAudit LireFiltre(string? code) => DefinitionsFiltres.FirstOrDefault(d => d.Code == code, DefinitionsFiltres[0]).Filtre;

    public static string? NettoyerRecherche(string? q)
    {
        var t = new string((q ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (t.Length == 0) return null;
        return t.Length > LongueurMaxRecherche ? t[..LongueurMaxRecherche].TrimEnd() : t;
    }

    public static string Adresse(PeriodeAudit periode, FiltreAudit filtre, string? texte, int page, bool csv = false)
    {
        var p = new List<string>();
        if (csv) p.Add("handler=Csv");
        if (periode != PeriodeAudit.SeptJours) p.Add("periode=" + Code(periode));
        if (filtre != FiltreAudit.Tous) p.Add("filtre=" + Code(filtre));
        if (!string.IsNullOrEmpty(texte)) p.Add("q=" + Uri.EscapeDataString(texte));
        if (page > 1) p.Add("p=" + page.ToString(CultureInfo.InvariantCulture));
        return p.Count == 0 ? UrlBase : UrlBase + "?" + string.Join('&', p);
    }

    private static IReadOnlyList<ChoixAuditVue> PeriodesVue(PeriodeAudit a) => DefinitionsPeriodes.Select(d => new ChoixAuditVue(d.Code, d.Libelle, d.Periode == a)).ToList();
    private static IReadOnlyList<ChoixAuditVue> FiltresVue(FiltreAudit a) => DefinitionsFiltres.Select(d => new ChoixAuditVue(d.Code, d.Libelle, d.Filtre == a)).ToList();

    private static string SousPeriode(PeriodeAudit p) => p switch
    {
        PeriodeAudit.Aujourdhui => "aujourd'hui",
        PeriodeAudit.SeptJours => "7 derniers jours",
        _ => "30 derniers jours",
    };

    public static LigneAuditVue Ligne(EntreeAudit e)
    {
        var refus = ClassementAudit.EstRefus(e);
        var sensible = ClassementAudit.EstSensible(e);
        return new LigneAuditVue(
            Format.DateHeure(e.Horodatage), e.Login ?? "inconnu", ClassementAudit.Libelle(e), e.Action, e.Ressource, e.AdresseIp, e.Resultat,
            refus ? StatutPastille.Erreur : sensible ? StatutPastille.Attente : StatutPastille.Ok, sensible);
    }

    public static VueJournalAudit Depuis(PageAudit page, PeriodeAudit periode, FiltreAudit filtre, string? texte)
    {
        var r = page.Resume;
        var filtre_actif = filtre != FiltreAudit.Tous || texte is not null;
        var debut = page.Total == 0 ? 0 : (page.Page - 1) * page.Taille + 1;
        var fin = Math.Min(page.Total, page.Page * page.Taille);
        return new VueJournalAudit
        {
            Periode = periode, Filtre = filtre, Texte = texte,
            SousTitre = $"Toutes les actions des employés sur l'API Core, {SousPeriode(periode)}.",
            Periodes = PeriodesVue(periode), Filtres = FiltresVue(filtre),
            Kpis =
            [
                new("ÉVÉNEMENTS", Format.Entier(r.Evenements), "", SousPeriode(periode), TendanceKpi.Neutre),
                new("ACTIONS SENSIBLES", Format.Entier(r.Sensibles), "", "décisions, sécurité, exports", r.Sensibles > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("REFUS ET ERREURS", Format.Entier(r.Refuses), "", r.Refuses == 0 ? "aucun" : "codes 4xx et 5xx", r.Refuses > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("EMPLOYÉS", Format.Entier(r.Employes), "", "ayant agi sur la période", TendanceKpi.Neutre),
            ],
            Lignes = page.Entrees.Select(Ligne).ToList(),
            Pagination = page.Total == 0 ? null : new Pagination(page.Page, page.Taille, page.Total, n => Adresse(periode, filtre, texte, n)),
            Decompte = page.Total == 0 ? "Aucune entrée" : $"{debut} à {fin} sur {Format.Entier(page.Total)} entrée{(page.Total > 1 ? "s" : "")}",
            TitreVide = filtre_actif ? "Aucune entrée ne correspond" : "Aucune entrée sur cette période",
            TexteVide = filtre_actif ? "Élargissez la période ou retirez le filtre et la recherche." : "Le journal se remplit au fil des actions des employés.",
        };
    }

    public static VueJournalAudit Erreur(ApiCoreException e, string reference, PeriodeAudit periode, FiltreAudit filtre, string? texte) => new()
    {
        Periode = periode, Filtre = filtre, Texte = texte,
        Periodes = PeriodesVue(periode), Filtres = FiltresVue(filtre),
        Kpis = LibellesKpi.Select(l => new KpiAdminVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        MessageErreur = VueTableauDeBordAdmin.MessageErreurApi(e), ReferenceIncident = reference,
    };

    // ---------- Export CSV ----------

    public static string NomFichierCsv(DateTimeOffset maintenant) => $"journal-audit-{Format.EnAgence(maintenant):yyyy-MM-dd}.csv";

    private static readonly string[] EnTetesCsv = ["Date", "Employé", "Action", "Méthode et route", "Ressource", "Adresse IP", "Résultat", "Sensible"];

    /// <summary>Séparateur « ; », BOM UTF-8, protection contre l'injection de formule (comme l'état du jour).</summary>
    public static byte[] Csv(IEnumerable<EntreeAudit> entrees)
    {
        var sb = new StringBuilder();
        sb.AppendJoin(';', EnTetesCsv.Select(Cellule)).Append("\r\n");
        foreach (var e in entrees)
        {
            string[] c =
            [
                Format.EnAgence(e.Horodatage).ToString("dd'/'MM'/'yyyy HH\\:mm\\:ss", CultureInfo.InvariantCulture),
                e.Login ?? "inconnu", ClassementAudit.Libelle(e), e.Action, e.Ressource, e.AdresseIp, e.Resultat,
                ClassementAudit.EstSensible(e) ? "oui" : "non",
            ];
            sb.AppendJoin(';', c.Select(Cellule)).Append("\r\n");
        }
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    public static string Cellule(string valeur)
    {
        var v = valeur.Length > 0 && "=+-@\t\r".Contains(valeur[0]) ? "'" + valeur : valeur;
        return v.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
