using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;

namespace StarBank.BackOffice.Conseil.Clients;

public sealed record KpiClientsVue(string Libelle, string Valeur, string Unite, string Sous, TendanceKpi Tendance);

public sealed record FiltreVue(string Valeur, string Libelle, bool Actif);

public sealed record LigneClientVue(
    string Initiales, string Nom, string Type, string Numero, int Comptes, string Encours,
    string Acces, StatutPastille Pastille, string DerniereOperation, string Href);

/// <summary>Écran « Mes clients » (Liste-clients.dc.html), déjà mis en forme : la vue ne calcule rien.</summary>
public sealed class VueMesClients
{
    public const int TaillePage = 8;
    public const int LongueurMaxRecherche = 100;

    public required FiltreClients Filtre { get; init; }
    public required string? Texte { get; init; }
    public IReadOnlyList<KpiClientsVue> Kpis { get; init; } = [];
    public IReadOnlyList<FiltreVue> Filtres { get; init; } = [];
    public IReadOnlyList<LigneClientVue> Lignes { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public Pagination? Pagination { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    /// <summary>Adresse de la liste affichée (Réessayer).</summary>
    public string Url => Adresse(Filtre, Texte, Pagination?.Page ?? 1);

    private static readonly (FiltreClients Filtre, string Code, string Libelle)[] Definitions =
    [
        (FiltreClients.Tous, "tous", "Tous"),
        (FiltreClients.Particuliers, "particuliers", "Particuliers"),
        (FiltreClients.Professionnels, "professionnels", "Professionnels"),
        (FiltreClients.AccesActif, "actif", "Accès actif"),
        (FiltreClients.AccesGele, "gele", "Accès gelé"),
        (FiltreClients.SansAcces, "sans", "Sans accès"),
    ];

    private static readonly string[] LibellesKpi = ["CLIENTS", "ENCOURS", "COMPTES OUVERTS CE MOIS", "ACCÈS EN LIGNE ACTIFS"];

    public static string Code(FiltreClients f) => Definitions.First(d => d.Filtre == f).Code;

    /// <summary>Valeur de l'adresse → filtre ; toute autre valeur donne « Tous ».</summary>
    public static FiltreClients LireFiltre(string? code) =>
        Definitions.FirstOrDefault(d => d.Code == code, Definitions[0]).Filtre;

    /// <summary>Recherche nettoyée : espaces retirés, 100 caractères au plus, null si vide.</summary>
    public static string? NettoyerRecherche(string? q)
    {
        var t = q?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > LongueurMaxRecherche ? t[..LongueurMaxRecherche].TrimEnd() : t;
    }

    /// <summary>« /Conseil/Clients?filtre=gele&amp;q=bello&amp;p=2 », sans les valeurs par défaut.</summary>
    public static string Adresse(FiltreClients filtre, string? texte, int page)
    {
        var parametres = new List<string>();
        if (filtre != FiltreClients.Tous) parametres.Add("filtre=" + Code(filtre));
        if (!string.IsNullOrEmpty(texte)) parametres.Add("q=" + Uri.EscapeDataString(texte));
        if (page > 1) parametres.Add("p=" + page);
        return parametres.Count == 0 ? LiensConseil.MesClients : LiensConseil.MesClients + "?" + string.Join('&', parametres);
    }

    private static IReadOnlyList<FiltreVue> FiltresVue(FiltreClients actif, int? total) =>
        Definitions.Select(d => new FiltreVue(d.Code,
            d.Filtre == FiltreClients.Tous && total is { } n ? $"{d.Libelle} · {Format.Entier(n)}" : d.Libelle,
            d.Filtre == actif)).ToList();

    public static VueMesClients Depuis(PortefeuilleClients p, FiltreClients filtre, string? texte, DateTimeOffset maintenant)
    {
        var r = p.Resume;
        var filtreOuRecherche = filtre != FiltreClients.Tous || texte is not null;
        var premier = (p.Page - 1) * p.Taille + 1;
        var dernier = premier + p.Clients.Count - 1;

        return new VueMesClients
        {
            Filtre = filtre,
            Texte = texte,
            Kpis =
            [
                new("CLIENTS", Format.Entier(r.Clients), "",
                    r.NouveauxClientsMois switch { 0 => "aucun nouveau ce mois", 1 => "dont 1 nouveau ce mois", var n => $"dont {n} nouveaux ce mois" },
                    r.NouveauxClientsMois > 0 ? TendanceKpi.Hausse : TendanceKpi.Neutre),
                new("ENCOURS", (r.Encours / 1_000_000m).ToString("0.0", Format.Nombres), " M FCFA",
                    $"{Format.Pourcentage(r.VariationEncoursMensuellePourcent)} par mois",
                    r.VariationEncoursMensuellePourcent >= 0 ? TendanceKpi.Hausse : TendanceKpi.Alerte),
                new("COMPTES OUVERTS CE MOIS", Format.Entier(r.ComptesOuvertsMois), "",
                    r.ComptesEpargneOuvertsMois switch { 0 => "aucun compte épargne", 1 => "dont 1 compte épargne", var n => $"dont {n} comptes épargne" },
                    TendanceKpi.Neutre),
                new("ACCÈS EN LIGNE ACTIFS", Format.Entier(r.AccesEnLigneActifs), "",
                    r.DemandesAccesEnAttente switch { 0 => "aucune demande à traiter", 1 => "1 demande à traiter", var n => $"{n} demandes à traiter" },
                    r.DemandesAccesEnAttente > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            Filtres = FiltresVue(filtre, r.Clients),
            Lignes = p.Clients.Select(c => Ligne(c, maintenant)).ToList(),
            Decompte = p.Total switch
            {
                0 => filtreOuRecherche ? "0 client correspondant" : "Aucun client dans votre portefeuille",
                _ when filtreOuRecherche => $"Affichage {premier} – {dernier} sur {Format.Entier(p.Total)} {(p.Total == 1 ? "client correspondant" : "clients correspondants")}",
                _ => $"Affichage {premier} – {dernier} sur {Format.Entier(p.Total)} {(p.Total == 1 ? "client" : "clients")}"
            },
            Pagination = p.Total == 0 ? null : new Pagination(p.Page, p.Taille, p.Total, n => Adresse(filtre, texte, n)),
        };
    }

    public static VueMesClients Erreur(ApiCoreException e, string reference, FiltreClients filtre, string? texte) => new()
    {
        Filtre = filtre,
        Texte = texte,
        Kpis = LibellesKpi.Select(l => new KpiClientsVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        Filtres = FiltresVue(filtre, null),
        MessageErreur = e.EstIndisponible
            ? $"L'API Core ne répond pas ({e.CodeAffiche}). Vos données ne sont pas perdues."
            : $"L'API Core a refusé la demande ({e.CodeAffiche}). Vos données ne sont pas perdues.",
        ReferenceIncident = reference,
    };

    public static LigneClientVue Ligne(ClientResume c, DateTimeOffset maintenant)
    {
        var (acces, pastille) = c.Acces switch
        {
            AccesEnLigne.Actif => ("Actif", StatutPastille.Ok),
            AccesEnLigne.Gele => ("Gelé", StatutPastille.Erreur),
            _ => ("Sans accès", StatutPastille.Contour)
        };
        return new LigneClientVue(
            Revendications.Initiales(c.NomComplet), c.NomComplet,
            c.Type == TypeClient.Professionnel ? "Professionnel" : "Particulier",
            c.NumeroClient, c.NombreComptes, Format.Francs(c.Encours), acces, pastille,
            c.DerniereOperation is { } d ? Format.JourEtHeure(d, maintenant) : "—",
            LiensConseil.FicheClient(c.Id));
    }
}
