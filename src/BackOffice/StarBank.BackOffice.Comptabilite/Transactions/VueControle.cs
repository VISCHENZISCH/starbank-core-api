using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Comptabilite.ApiCore;

namespace StarBank.BackOffice.Comptabilite.Transactions;

public sealed record SoldeFauxVue(string Compte, string Client, string Solde, string Calcule, string Ecart);

public sealed record CaisseControleeVue(
    Guid Id, string Jour, string Guichetier, string Attendues, string Comptees, string Ecart, bool EcartNegatif,
    string Statut, StatutPastille Pastille, string? Detail, string? HrefExpliquer, string? HrefCloturer);

/// <summary>Écran « Contrôle interne » de la comptabilité, déjà mis en forme.</summary>
public sealed class VueControle
{
    public const string UrlBase = "/Comptabilite/Controle";

    public IReadOnlyList<KpiHistoriqueVue> Kpis { get; init; } = [];
    public IReadOnlyList<SoldeFauxVue> Soldes { get; init; } = [];
    public IReadOnlyList<CaisseControleeVue> Caisses { get; init; } = [];
    public string DernierControle { get; init; } = string.Empty;

    /// <summary>« Les 200 premiers sur 350 », si la liste est coupée.</summary>
    public string? SoldesCoupes { get; init; }

    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }
    public bool EnErreur => MessageErreur is not null;

    public static string Adresse(Guid caisse) => $"{UrlBase}?expliquer={caisse}";

    public static string AdresseCloture(Guid caisse) => $"{UrlBase}?cloturer={caisse}";

    /// <param name="login">Comptable qui regarde l'écran : il n'explique pas une caisse qu'il a lui-même comptée.</param>
    public static CaisseControleeVue Caisse(CaisseControlee c, DateTimeOffset maintenant, string? login = null)
    {
        var comptee = c.ClotureePar is not null && c.ClotureePar == login;
        var (statut, pastille) = c.Etat switch
        {
            EtatCaisseControlee.AExpliquer => ("À expliquer", StatutPastille.Attente),
            EtatCaisseControlee.NonCloturee => ("Non clôturée", StatutPastille.Erreur),
            _ => ("Expliqué", StatutPastille.Info),
        };
        var detail = c.Etat switch
        {
            EtatCaisseControlee.NonCloturee => "Le guichetier peut la clôturer. S'il est absent, faites-le ici.",
            EtatCaisseControlee.Expliquee when c.ExpliqueLe is { } le => $"{c.ExpliquePar} · {Format.JourEtHeure(le, maintenant)} · {c.Motif}",
            _ when comptee => "Vous l'avez comptée : une autre personne doit expliquer l'écart.",
            _ when c.ClotureePar is not null => $"Comptée par {c.ClotureePar}, guichetier absent.",
            _ => null,
        };
        return new CaisseControleeVue(c.Id, VueEtatDuJour.DateLongue(c.Jour), c.Guichetier,
            c.EspecesAttendues is { } a ? Format.Francs(a) : "—", c.EspecesComptees is { } n ? Format.Francs(n) : "—",
            VueRapprochements.Signe(c.Ecart), c.Ecart < 0, statut, pastille, detail,
            c.Etat == EtatCaisseControlee.AExpliquer && !comptee ? Adresse(c.Id) : null,
            c.Etat == EtatCaisseControlee.NonCloturee ? AdresseCloture(c.Id) : null);
    }

    public static VueControle Depuis(ControleInterne c, DateTimeOffset maintenant, string? login = null)
    {
        var ecarts = c.Caisses.Where(x => x.Etat == EtatCaisseControlee.AExpliquer).ToList();
        var oubliees = c.Caisses.Count(x => x.Etat == EtatCaisseControlee.NonCloturee);
        return new VueControle
        {
            Kpis =
            [
                new("COMPTES VÉRIFIÉS", Format.Entier(c.Comptes), "", "à l'instant", TendanceKpi.Neutre),
                new("SOLDES FAUX", Format.Entier(c.NombreSoldesFaux), "", c.NombreSoldesFaux == 0 ? "tous sont justes" : "à corriger",
                    c.NombreSoldesFaux > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("ÉCARTS DE CAISSE", Format.Entier(ecarts.Count), "",
                    ecarts.Count == 0 ? "rien à expliquer" : "total " + VueRapprochements.Signe(ecarts.Sum(x => x.Ecart)),
                    ecarts.Count > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("CAISSES NON CLÔTURÉES", Format.Entier(oubliees), "", oubliees == 0 ? "aucune oubliée" : "jours précédents",
                    oubliees > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            Soldes = c.SoldesFaux.Select(s => new SoldeFauxVue(s.NumeroCompte, s.Client, Format.Francs(s.Solde),
                Format.Francs(s.SoldeCalcule), VueRapprochements.Signe(s.Solde - s.SoldeCalcule))).ToList(),
            SoldesCoupes = c.NombreSoldesFaux > c.SoldesFaux.Count
                ? $"Les {Format.Entier(c.SoldesFaux.Count)} premiers sur {Format.Entier(c.NombreSoldesFaux)}." : null,
            Caisses = c.Caisses.Select(x => Caisse(x, maintenant, login)).ToList(),
            DernierControle = c.DernierControle is { } d
                ? $"Dernier contrôle automatique : {Format.EnPhrase(Format.JourEtHeure(d.FaitLe, maintenant))}, "
                  + d.SoldesFaux switch { 0 => "aucun solde faux.", 1 => "1 solde faux.", var n => $"{Format.Entier(n)} soldes faux." }
                : "Le contrôle automatique se fait chaque jour à partir de 6 h. Aucun n'a encore eu lieu.",
        };
    }

    public static VueControle Erreur(ApiCoreException e, string reference) => new()
    {
        Kpis = new[] { "COMPTES VÉRIFIÉS", "SOLDES FAUX", "ÉCARTS DE CAISSE", "CAISSES NON CLÔTURÉES" }
            .Select(l => new KpiHistoriqueVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        MessageErreur = e.EstIndisponible
            ? $"L'API Core ne répond pas ({e.CodeAffiche}). Ce qui a déjà été enregistré n'est pas perdu."
            : $"L'API Core a refusé la demande ({e.CodeAffiche}).",
        ReferenceIncident = reference,
    };
}
