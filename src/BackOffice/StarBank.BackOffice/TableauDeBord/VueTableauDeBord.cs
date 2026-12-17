using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.TableauDeBord;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.TableauDeBord;

public enum EtatTableau { Donnees, Chargement, Vide, Erreur }

public sealed record KpiVue(string Libelle, string Valeur, string Unite, string Sous, TendanceKpi Tendance);

public sealed record BarreVue(string Libelle, string LibelleComplet, string Valeur, string ClasseHauteur, bool Actif);

public sealed record TacheVue(string Titre, string Detail, string Icone, string Href);

public sealed record ActiviteVue(
    string Initiales, string Client, string Operation, string Compte,
    string Montant, bool Credit, string Statut, StatutPastille Pastille, string Heure);

/// <summary>Un choix d'un groupe segmenté (période, échelle).</summary>
public sealed record ChoixVue(string Valeur, string Libelle, bool Actif);

/// <summary>
/// Tout ce que la vue _TableauDeBord affiche, déjà mis en forme (maquette Tableau-de-bord.dc.html) :
/// la vue ne calcule rien.
/// </summary>
public sealed class VueTableauDeBord
{
    public required EtatTableau Etat { get; init; }
    /// <summary>Préfixe des id, pour que la copie « chargement » de la page n'en duplique aucun.</summary>
    public required string Prefixe { get; init; }
    public required string Proprietaire { get; init; }
    public required string Horodatage { get; init; }
    public required PeriodeTableau Periode { get; init; }
    public required EchelleEncours Echelle { get; init; }
    public IReadOnlyList<KpiVue> Kpis { get; init; } = [];
    public IReadOnlyList<BarreVue> Barres { get; init; } = [];
    public string TotalEncours { get; init; } = string.Empty;
    public IReadOnlyList<TacheVue> Taches { get; init; } = [];
    public IReadOnlyList<ActiviteVue> Activites { get; init; } = [];
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public IReadOnlyList<ChoixVue> Periodes =>
    [
        new(FormatTableau.Code(PeriodeTableau.Mois), "Ce mois", Periode == PeriodeTableau.Mois),
        new(FormatTableau.Code(PeriodeTableau.Trimestre), "Trimestre", Periode == PeriodeTableau.Trimestre),
        new(FormatTableau.Code(PeriodeTableau.Annee), "Année", Periode == PeriodeTableau.Annee),
    ];

    public IReadOnlyList<ChoixVue> Echelles =>
    [
        new(FormatTableau.Code(EchelleEncours.Mensuel), "Mensuel", Echelle == EchelleEncours.Mensuel),
        new(FormatTableau.Code(EchelleEncours.Annuel), "Annuel", Echelle == EchelleEncours.Annuel),
    ];

    public string CodePeriode => FormatTableau.Code(Periode);
    public string CodeEchelle => FormatTableau.Code(Echelle);

    /// <summary>Adresse de la page pour la période et l'échelle affichées (Réessayer, historique).</summary>
    public string Url => $"/?periode={CodePeriode}&echelle={CodeEchelle}";

    public const string UrlOuvrirCompte = "/Conseil/Clients/OuvrirCompte";
    public const string UrlMesClients = "/Conseil/Clients";
    public const string UrlNouveauClient = "/AVenir?ecran=Nouveau client";

    private static readonly string[] LibellesKpi = ["ENCOURS", "NOUVEAUX CLIENTS", "COMPTES OUVERTS", "ACCÈS EN LIGNE ACTIFS"];

    public static VueTableauDeBord Donnees(TableauDeBordConseiller d, PeriodeTableau periode, EchelleEncours echelle, string proprietaire)
    {
        if (d.EstVide) return Vide(d.AuDate, periode, echelle, proprietaire);
        return new VueTableauDeBord
        {
            Etat = EtatTableau.Donnees,
            Prefixe = "tdb",
            Proprietaire = proprietaire,
            Horodatage = $"Votre portefeuille au {FormatTableau.DateHeure(d.AuDate)}",
            Periode = periode,
            Echelle = echelle,
            Kpis = FormatTableau.Kpis(d, periode),
            Barres = FormatTableau.Barres(d.SerieEncours, echelle),
            TotalEncours = FormatTableau.Millions(d.Encours),
            Taches = d.Taches.Select(FormatTableau.Tache).ToList(),
            Activites = d.Activites.Select(FormatTableau.Activite).ToList(),
        };
    }

    public static VueTableauDeBord Vide(DateTimeOffset auDate, PeriodeTableau periode, EchelleEncours echelle, string proprietaire) => new()
    {
        Etat = EtatTableau.Vide,
        Prefixe = "tdb",
        Proprietaire = proprietaire,
        Horodatage = $"Votre portefeuille au {FormatTableau.DateHeure(auDate)}",
        Periode = periode,
        Echelle = echelle,
        Kpis = LibellesKpi.Select(l => new KpiVue(l, "—", "", "pas encore de données", TendanceKpi.Vide)).ToList(),
    };

    public static VueTableauDeBord Chargement(PeriodeTableau periode, EchelleEncours echelle, string proprietaire) => new()
    {
        Etat = EtatTableau.Chargement,
        Prefixe = "tdb-sk",
        Proprietaire = proprietaire,
        Horodatage = "Mise à jour en cours…",
        Periode = periode,
        Echelle = echelle,
        Kpis = LibellesKpi.Select(l => new KpiVue(l, "", "", "", TendanceKpi.Neutre)).ToList(),
    };

    public static VueTableauDeBord Erreur(ApiCoreException e, string reference, DateTimeOffset? derniereReussite, DateTimeOffset maintenant,
        PeriodeTableau periode, EchelleEncours echelle, string proprietaire) => new()
    {
        Etat = EtatTableau.Erreur,
        Prefixe = "tdb",
        Proprietaire = proprietaire,
        Horodatage = derniereReussite is { } r
            ? $"Dernière mise à jour réussie : {FormatTableau.Quand(r, maintenant)}"
            : "Aucune mise à jour réussie depuis votre connexion",
        Periode = periode,
        Echelle = echelle,
        Kpis = LibellesKpi.Select(l => new KpiVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        MessageErreur = e.EstIndisponible
            ? $"L'API Core ne répond pas ({e.CodeAffiche}). Vos données ne sont pas perdues."
            : $"L'API Core a refusé la demande ({e.CodeAffiche}). Vos données ne sont pas perdues.",
        ReferenceIncident = reference,
    };
}

/// <summary>Mise en forme française des chiffres du tableau de bord (indépendante de la culture du serveur).</summary>
public static class FormatTableau
{
    /// <summary>Heure de l'agence (Bénin, UTC+1 toute l'année).</summary>
    public static readonly TimeSpan HeureAgence = TimeSpan.FromHours(1);

    private static readonly NumberFormatInfo Nombres = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = " ",
        NumberGroupSizes = [3],
        NegativeSign = "−",
    };

    private static readonly string[] Mois =
        ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];

    private static readonly string[] MoisCourts =
        ["Janv.", "Févr.", "Mars", "Avr.", "Mai", "Juin", "Juil.", "Août", "Sept.", "Oct.", "Nov.", "Déc."];

    public static string Code(PeriodeTableau p) => p switch
    {
        PeriodeTableau.Trimestre => "trimestre",
        PeriodeTableau.Annee => "annee",
        _ => "mois"
    };

    public static string Code(EchelleEncours e) => e == EchelleEncours.Annuel ? "annuel" : "mensuel";

    /// <summary>Valeur de l'adresse → période ; toute autre valeur donne le mois en cours.</summary>
    public static PeriodeTableau LirePeriode(string? valeur) => valeur switch
    {
        "trimestre" => PeriodeTableau.Trimestre,
        "annee" => PeriodeTableau.Annee,
        _ => PeriodeTableau.Mois
    };

    public static EchelleEncours LireEchelle(string? valeur) => valeur == "annuel" ? EchelleEncours.Annuel : EchelleEncours.Mensuel;

    /// <summary>412 800 000 → « 412,8 M ».</summary>
    public static string Millions(decimal montant) => (montant / 1_000_000m).ToString("0.0", Nombres) + " M";

    /// <summary>150 000 → « 150 000 F » (espace insécable).</summary>
    public static string Francs(decimal montant) => montant.ToString("#,0", Nombres) + " F";

    /// <summary>« 15 décembre 2026, 17:49 », à l'heure de l'agence.</summary>
    public static string DateHeure(DateTimeOffset d)
    {
        var l = d.ToOffset(HeureAgence);
        return $"{l.Day} {Mois[l.Month - 1]} {l.Year}, {l:HH\\:mm}";
    }

    /// <summary>« aujourd'hui, 08:02 » ou « 14 décembre 2026, 18:10 ».</summary>
    public static string Quand(DateTimeOffset d, DateTimeOffset maintenant)
    {
        var l = d.ToOffset(HeureAgence);
        return l.Date == maintenant.ToOffset(HeureAgence).Date ? $"aujourd'hui, {l:HH\\:mm}" : DateHeure(d);
    }

    public static IReadOnlyList<KpiVue> Kpis(TableauDeBordConseiller d, PeriodeTableau periode)
    {
        var variation = d.VariationEncoursPourcent;
        var sousEncours = $"{Signe(variation)}{Math.Abs(variation).ToString("0.0", Nombres)} % {periode switch
        {
            PeriodeTableau.Trimestre => "ce trimestre",
            PeriodeTableau.Annee => "cette année",
            _ => "ce mois"
        }}";

        var reference = periode switch
        {
            PeriodeTableau.Trimestre => "au trimestre précédent",
            PeriodeTableau.Annee => $"à {d.AuDate.ToOffset(HeureAgence).Year - 1}",
            _ => "à " + Mois[d.AuDate.ToOffset(HeureAgence).AddMonths(-1).Month - 1]
        };
        var ecart = d.NouveauxClients - d.NouveauxClientsPeriodePrecedente;
        var sousNouveaux = ecart == 0 ? $"stable par rapport {reference}" : $"{Signe(ecart)}{Math.Abs(ecart)} par rapport {reference}";

        var sousComptes = d.ComptesEpargneOuverts switch
        {
            0 => "aucun compte épargne",
            1 => "dont 1 compte épargne",
            var n => $"dont {n} comptes épargne"
        };

        var part = d.Clients == 0 ? 0 : (int)Math.Round(d.AccesEnLigneActifs * 100m / d.Clients, MidpointRounding.AwayFromZero);

        return
        [
            new("ENCOURS", (d.Encours / 1_000_000m).ToString("0.0", Nombres), " M\u00A0FCFA", sousEncours,
                variation >= 0 ? TendanceKpi.Hausse : TendanceKpi.Alerte),
            new("NOUVEAUX CLIENTS", d.NouveauxClients.ToString(Nombres), "", sousNouveaux,
                ecart > 0 ? TendanceKpi.Hausse : ecart < 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            new("COMPTES OUVERTS", d.ComptesOuverts.ToString(Nombres), "", sousComptes, TendanceKpi.Neutre),
            new("ACCÈS EN LIGNE ACTIFS", d.AccesEnLigneActifs.ToString(Nombres), $" / {d.Clients.ToString("#,0", Nombres)}",
                $"{part} % du portefeuille", TendanceKpi.Neutre),
        ];
    }

    /// <summary>
    /// Barres de l'histogramme : hauteur de 20 % à 70 % (maquette), la dernière barre est sélectionnée.
    /// </summary>
    public static IReadOnlyList<BarreVue> Barres(IReadOnlyList<PointEncours> serie, EchelleEncours echelle)
    {
        if (serie.Count == 0) return [];
        var max = serie.Max(p => p.Encours);
        return serie.Select((p, i) =>
        {
            var hauteur = max <= 0 ? 20 : 20 + (int)Math.Round(p.Encours / max * 50m, MidpointRounding.AwayFromZero);
            var (court, complet) = echelle == EchelleEncours.Annuel
                ? (p.Date.Year.ToString(CultureInfo.InvariantCulture),
                   p.EnCours ? $"{Mois[p.Date.Month - 1]} {p.Date.Year}" : $"Fin {p.Date.Year}")
                : (MoisCourts[p.Date.Month - 1], $"{Mois[p.Date.Month - 1]} {p.Date.Year}");
            return new BarreVue(court, complet.ToUpperInvariant(), Millions(p.Encours), $"h-{Math.Clamp(hauteur, 20, 70)}", i == serie.Count - 1);
        }).ToList();
    }

    public static TacheVue Tache(TacheConseiller t) => new(t.Titre, t.Detail,
        t.Type switch
        {
            TypeTache.DemandesAccesEnLigne => "cle",
            TypeTache.DepotAConfirmer => "especes",
            TypeTache.PieceExpiree => "document",
            _ => "personne"
        },
        t.Type switch
        {
            TypeTache.DemandesAccesEnLigne => "/AVenir?ecran=Accès en ligne",
            TypeTache.DepotAConfirmer => "/AVenir?ecran=Comptes",
            // Fiche client : écran 4.
            _ => "/AVenir?ecran=Fiche client"
        });

    public static ActiviteVue Activite(ActiviteRecente a)
    {
        var montant = a.Montant is not { } m ? "—" : a.Sens switch
        {
            SensOperation.Credit => "+" + Francs(m),
            SensOperation.Debit => "−" + Francs(m),
            _ => Francs(m)
        };
        var (statut, pastille) = a.Statut switch
        {
            StatutOperation.Validee => ("Validée", StatutPastille.Ok),
            StatutOperation.EnAttente => ("En attente", StatutPastille.Attente),
            _ => ("Rejetée", StatutPastille.Erreur)
        };
        return new ActiviteVue(Revendications.Initiales(a.Client), a.Client, a.Operation, a.NumeroCompte ?? "—",
            montant, a.Montant is not null && a.Sens == SensOperation.Credit, statut, pastille,
            a.Date.ToOffset(HeureAgence).ToString("HH\\:mm", CultureInfo.InvariantCulture));
    }

    private static string Signe(decimal v) => v < 0 ? "−" : "+";
}
