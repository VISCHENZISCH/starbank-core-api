using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;

namespace StarBank.BackOffice.RH.Employes;

public enum FiltreEmployes { Tous, Guichet, Conseil, Comptabilite, RH, Administration, Desactives }

public sealed record KpiVue(string Libelle, string Valeur, string Sous, TendanceKpi Tendance);

public sealed record FiltreVue(string Valeur, string Libelle, bool Actif);

public sealed record LigneEmployeVue(string Initiales, string Nom, string Login, string Matricule, string Role,
    string Statut, StatutPastille Pastille, bool Provisoire, string DerniereConnexion, string Href,
    string? Poste = null, string? Adresse = null, bool PosteInconnu = false);

/// <summary>Écran « Employés » de la RH (pas de maquette : DESIGN.md et Liste-clients.dc.html), déjà mis en forme.</summary>
public sealed class VueEmployes
{
    public const int TaillePage = 10;
    public const int LongueurMaxRecherche = 100;

    public required FiltreEmployes Filtre { get; init; }
    public required string? Texte { get; init; }
    public IReadOnlyList<KpiVue> Kpis { get; init; } = [];
    public IReadOnlyList<FiltreVue> Filtres { get; init; } = [];
    public IReadOnlyList<LigneEmployeVue> Lignes { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public Pagination? Pagination { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;
    public string Url => Adresse(Filtre, Texte, Pagination?.Page ?? 1);

    private static readonly (FiltreEmployes Filtre, string Code, string Libelle, string? Role)[] Definitions =
    [
        (FiltreEmployes.Tous, "tous", "Tous", null),
        (FiltreEmployes.Guichet, "guichet", "Guichet", RolesApi.Guichetier),
        (FiltreEmployes.Conseil, "conseil", "Conseil", RolesApi.Conseiller),
        (FiltreEmployes.Comptabilite, "comptabilite", "Comptabilité", RolesApi.Comptable),
        (FiltreEmployes.RH, "rh", "RH", RolesApi.RH),
        (FiltreEmployes.Administration, "admin", "Administration", RolesApi.Administrateur),
        (FiltreEmployes.Desactives, "desactives", "Désactivés", null),
    ];

    private static readonly string[] LibellesKpi = ["EMPLOYÉS ACTIFS", "DÉSACTIVÉS", "MOTS DE PASSE PROVISOIRES", "CONNECTÉS AUJOURD'HUI"];

    public static FiltreEmployes LireFiltre(string? code) => Definitions.FirstOrDefault(d => d.Code == code, Definitions[0]).Filtre;

    public static string? NettoyerRecherche(string? q)
    {
        var t = q?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > LongueurMaxRecherche ? t[..LongueurMaxRecherche].TrimEnd() : t;
    }

    public static string Adresse(FiltreEmployes filtre, string? texte, int page)
    {
        var p = new List<string>();
        if (filtre != FiltreEmployes.Tous) p.Add("filtre=" + Definitions.First(d => d.Filtre == filtre).Code);
        if (!string.IsNullOrEmpty(texte)) p.Add("q=" + Uri.EscapeDataString(texte));
        if (page > 1) p.Add("p=" + page);
        return p.Count == 0 ? LiensRH.Employes : LiensRH.Employes + "?" + string.Join('&', p);
    }

    private static bool Correspond(Employe e, FiltreEmployes f) => f switch
    {
        FiltreEmployes.Tous => true,
        FiltreEmployes.Desactives => !e.Actif,
        _ => e.Role == Definitions.First(d => d.Filtre == f).Role
    };

    private static bool Contient(string source, string texte) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(source, texte, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private static IReadOnlyList<FiltreVue> FiltresVue(FiltreEmployes actif, int? total) =>
        Definitions.Select(d => new FiltreVue(d.Code,
            d.Filtre == FiltreEmployes.Tous && total is { } n ? $"{d.Libelle} · {Format.Entier(n)}" : d.Libelle, d.Filtre == actif)).ToList();

    /// <summary>L'API renvoie tout l'effectif : le filtre, la recherche et la pagination se font ici.</summary>
    public static VueEmployes Depuis(IReadOnlyList<Employe> tous, FiltreEmployes filtre, string? texte, int page, DateTimeOffset maintenant, ConfigurationPostes postes)
    {
        var resultat = tous.Where(e => Correspond(e, filtre))
            .Where(e => texte is null || Contient(e.Nom, texte) || Contient(e.Matricule, texte) || Contient(e.Login, texte))
            .ToList();
        var pages = Math.Max(1, (int)Math.Ceiling(resultat.Count / (double)TaillePage));
        page = Math.Clamp(page, 1, pages);
        var lignes = resultat.Skip((page - 1) * TaillePage).Take(TaillePage).Select(e => Ligne(e, maintenant, postes)).ToList();
        var premier = (page - 1) * TaillePage + 1;
        var dernier = premier + lignes.Count - 1;
        var actifs = tous.Count(e => e.Actif);
        var desactives = tous.Count - actifs;
        var provisoires = tous.Count(e => e.Actif && e.DoitChangerMotDePasse);
        var jour = Format.EnAgence(maintenant).Date;
        var connectes = tous.Count(e => e.DerniereConnexion is { } d && Format.EnAgence(d).Date == jour);
        var filtreOuRecherche = filtre != FiltreEmployes.Tous || texte is not null;

        return new VueEmployes
        {
            Filtre = filtre,
            Texte = texte,
            Kpis =
            [
                new(LibellesKpi[0], Format.Entier(actifs), $"sur {Format.Entier(tous.Count)} comptes", TendanceKpi.Neutre),
                new(LibellesKpi[1], Format.Entier(desactives), desactives switch { 0 => "aucun compte coupé", 1 => "1 compte coupé", var n => $"{n} comptes coupés" }, TendanceKpi.Neutre),
                new(LibellesKpi[2], Format.Entier(provisoires), provisoires switch { 0 => "tous changés", 1 => "1 à changer à la 1re connexion", var n => $"{n} à changer à la 1re connexion" },
                    provisoires > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new(LibellesKpi[3], Format.Entier(connectes), "sur le back-office", TendanceKpi.Neutre),
            ],
            Filtres = FiltresVue(filtre, tous.Count),
            Lignes = lignes,
            Decompte = resultat.Count switch
            {
                0 => filtreOuRecherche ? "0 employé correspondant" : "Aucun employé",
                _ when filtreOuRecherche => $"Affichage {premier} – {dernier} sur {Format.Entier(resultat.Count)} {(resultat.Count == 1 ? "employé correspondant" : "employés correspondants")}",
                _ => $"Affichage {premier} – {dernier} sur {Format.Entier(resultat.Count)} {(resultat.Count == 1 ? "employé" : "employés")}"
            },
            Pagination = resultat.Count == 0 ? null : new Pagination(page, TaillePage, resultat.Count, n => Adresse(filtre, texte, n)),
        };
    }

    public static VueEmployes Erreur(ApiCoreException e, string reference, FiltreEmployes filtre, string? texte) => new()
    {
        Filtre = filtre,
        Texte = texte,
        Kpis = LibellesKpi.Select(l => new KpiVue(l, "—", "indisponible", TendanceKpi.Vide)).ToList(),
        Filtres = FiltresVue(filtre, null),
        MessageErreur = MessageErreurApi(e),
        ReferenceIncident = reference,
    };

    public const string MessageSessionExpiree =
        "Votre session a expiré ou a été coupée (second facteur réinitialisé, rôle changé…) : déconnectez-vous puis reconnectez-vous.";

    /// <summary>401 = jeton refusé par l'API (session expirée ou révoquée), à ne pas confondre avec un refus métier ou une panne.</summary>
    public static string MessageErreurApi(ApiCoreException e) => e switch
    {
        { EstIndisponible: true } => $"L'API Core ne répond pas ({e.CodeAffiche}). Vos données ne sont pas perdues.",
        { Statut: System.Net.HttpStatusCode.Unauthorized } => MessageSessionExpiree,
        _ => $"L'API Core a refusé la demande ({e.CodeAffiche}). Vos données ne sont pas perdues."
    };

    public static (string Libelle, StatutPastille Statut) Statut(Employe e) =>
        e.Actif ? ("Actif", StatutPastille.Ok) : ("Désactivé", StatutPastille.Erreur);

    public static LigneEmployeVue Ligne(Employe e, DateTimeOffset maintenant, ConfigurationPostes postes)
    {
        var (statut, pastille) = Statut(e);
        return new LigneEmployeVue(Revendications.Initiales(e.Nom), e.Nom, e.Login, e.Matricule, RolesApi.Libelle(e.Role),
            statut, pastille, e.Actif && e.DoitChangerMotDePasse,
            e.DerniereConnexion is { } d ? Format.JourEtHeure(d, maintenant) : "jamais", LiensRH.FicheEmploye(e.Id),
            e.DerniereAdresseIp is { } ip ? postes.NomAffiche(ip) : null, e.DerniereAdresseIp,
            e.DerniereAdresseIp is { } ip2 && postes.NomDe(ip2) is null);
    }
}
