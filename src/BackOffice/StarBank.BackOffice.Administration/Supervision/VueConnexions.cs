using System.Globalization;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Journal;

namespace StarBank.BackOffice.Administration.Supervision;

/// <param name="NiveauReussies">Hauteur de la barre, de 0 à 100 (classes h-N).</param>
public sealed record JourConnexionsVue(string Libelle, string Description, string Reussies, string Refusees, int NiveauReussies, int NiveauRefusees);

/// <param name="HrefJournal">Refus de ce compte dans le journal ; nul pour un identifiant inconnu, qui peut être une saisie personnelle à ne pas mettre dans une adresse.</param>
public sealed record CompteViseVue(string Login, bool Inexistant, string Refus, string Dernier, string? HrefJournal);

/// <summary>Écran « Connexions » : sept jours de connexions réussies et refusées, et les comptes les plus visés.</summary>
public sealed class VueConnexions
{
    public IReadOnlyList<KpiAdminVue> Kpis { get; init; } = [];
    public IReadOnlyList<JourConnexionsVue> Jours { get; init; } = [];
    public IReadOnlyList<string> Graduations { get; init; } = [];
    public IReadOnlyList<CompteViseVue> Comptes { get; init; } = [];
    public bool AucuneConnexion { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }
    public bool EnErreur => MessageErreur is not null;

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    public static VueConnexions Depuis(ConnexionsEmployes c, DateTimeOffset maintenant)
    {
        var reussies = c.Jours.Sum(j => j.Reussies);
        var refusees = c.Jours.Sum(j => j.Refusees);
        var bloquees = c.Jours.Sum(j => j.Bloquees);
        var aujourdhui = c.Jours.Count > 0 ? c.Jours[^1].Refusees : 0;
        var hier = c.Jours.Count > 1 ? c.Jours[^2].Refusees : 0;
        var (_, pas) = HistogrammeVue.Echelle(0, c.Jours.Select(j => Math.Max(j.Reussies, j.Refusees)).DefaultIfEmpty(0).Max(), 1);
        int Niveau(int n) => n == 0 ? 0 : Math.Clamp((int)Math.Round(n / (pas * HistogrammeVue.Intervalles) * 100m, MidpointRounding.AwayFromZero), 1, 100);

        return new VueConnexions
        {
            Kpis =
            [
                new("CONNEXIONS RÉUSSIES", Format.Entier(reussies), "", "sur 7 jours", TendanceKpi.Neutre),
                new("CONNEXIONS REFUSÉES", Format.Entier(refusees), "", refusees == 0 ? "aucun refus" : $"{Parts.Pourcent(refusees, reussies + refusees)} % des essais", TendanceKpi.Neutre),
                new("REFUS AUJOURD'HUI", Format.Entier(aujourdhui), "", $"hier : {Format.Entier(hier)}", aujourdhui > hier ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("ESSAIS BLOQUÉS", Format.Entier(bloquees), "", bloquees == 0 ? "limite jamais atteinte" : "trop d'essais à la suite", bloquees > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            AucuneConnexion = reussies + refusees == 0,
            Graduations = Enumerable.Range(0, HistogrammeVue.Intervalles + 1).Select(i => Format.Entier((int)(pas * (HistogrammeVue.Intervalles - i)))).ToList(),
            Jours = c.Jours.Select((j, i) => new JourConnexionsVue(
                i == c.Jours.Count - 1 ? "Aujourd'hui" : j.Jour.ToString("ddd d MMM", Francais),
                $"{j.Jour.ToString("dddd d MMMM", Francais)} : {VueTableauDeBordAdmin.Nombre(j.Reussies, "réussie")}, {VueTableauDeBordAdmin.Nombre(j.Refusees, "refusée")}",
                Format.Entier(j.Reussies), Format.Entier(j.Refusees), Niveau(j.Reussies), Niveau(j.Refusees))).ToList(),
            Comptes = c.ComptesVises.Select(v => new CompteViseVue(Masquage.Texte(v.Login), !v.LoginExistant, Format.Entier(v.Echecs),
                Format.JourEtHeure(v.Dernier, maintenant),
                v.LoginExistant ? VueJournalAudit.Adresse(PeriodeAudit.SeptJours, FiltreAudit.Refuses, v.Login, 1) : null)).ToList(),
        };
    }

    public static VueConnexions Erreur(ApiCoreException e, string reference) => new()
    {
        Kpis = new[] { "CONNEXIONS RÉUSSIES", "CONNEXIONS REFUSÉES", "REFUS AUJOURD'HUI", "ESSAIS BLOQUÉS" }
            .Select(l => new KpiAdminVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        MessageErreur = VueTableauDeBordAdmin.MessageErreurApi(e),
        ReferenceIncident = reference,
    };
}
