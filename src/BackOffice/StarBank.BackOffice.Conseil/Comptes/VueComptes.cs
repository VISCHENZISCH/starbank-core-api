using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Comptes;

public sealed record LigneCompteVue(
    string Numero, string Type, string Titulaire, string NumeroClient, string Solde,
    string Statut, StatutPastille Pastille, string DerniereOperation, string OuvertLe, string Href);

/// <summary>Écran « Comptes » du conseiller (pas de maquette : DESIGN.md et Liste-clients.dc.html), déjà mis en forme.</summary>
public sealed class VueComptes
{
    public const int TaillePage = 8;

    public required TypeCompte? Type { get; init; }
    public required StatutCompte? Statut { get; init; }
    public required string? Texte { get; init; }
    public IReadOnlyList<KpiClientsVue> Kpis { get; init; } = [];
    public IReadOnlyList<FiltreVue> Types { get; init; } = [];
    public IReadOnlyList<FiltreVue> Statuts { get; init; } = [];
    public IReadOnlyList<LigneCompteVue> Lignes { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public Pagination? Pagination { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    public string Url => Adresse(Type, Statut, Texte, Pagination?.Page ?? 1);

    private static readonly (TypeCompte? Type, string Code, string Libelle)[] DefinitionsTypes =
    [
        (null, "tous", "Tous"),
        (TypeCompte.Courant, "courant", "Courants"),
        (TypeCompte.Epargne, "epargne", "Épargne"),
        (TypeCompte.Professionnel, "pro", "Professionnels"),
    ];

    private static readonly (StatutCompte? Statut, string Code, string Libelle)[] DefinitionsStatuts =
    [
        (null, "tous", "Tous statuts"),
        (StatutCompte.Actif, "actif", "Actifs"),
        (StatutCompte.Bloque, "bloque", "Bloqués"),
        (StatutCompte.Cloture, "cloture", "Clôturés"),
    ];

    private static readonly string[] LibellesKpi = ["COMPTES", "ENCOURS", "ÉPARGNE", "BLOQUÉS"];

    public static TypeCompte? LireType(string? code) => DefinitionsTypes.FirstOrDefault(d => d.Code == code, DefinitionsTypes[0]).Type;
    public static StatutCompte? LireStatut(string? code) => DefinitionsStatuts.FirstOrDefault(d => d.Code == code, DefinitionsStatuts[0]).Statut;

    /// <summary>« /Conseil/Comptes?type=epargne&amp;statut=bloque&amp;q=0091&amp;p=2 », sans les valeurs par défaut.</summary>
    public static string Adresse(TypeCompte? type, StatutCompte? statut, string? texte, int page)
    {
        var p = new List<string>();
        if (type is not null) p.Add("type=" + DefinitionsTypes.First(d => d.Type == type).Code);
        if (statut is not null) p.Add("statut=" + DefinitionsStatuts.First(d => d.Statut == statut).Code);
        if (!string.IsNullOrEmpty(texte)) p.Add("q=" + Uri.EscapeDataString(texte));
        if (page > 1) p.Add("p=" + page);
        return p.Count == 0 ? LiensConseil.Comptes : LiensConseil.Comptes + "?" + string.Join('&', p);
    }

    private static IReadOnlyList<FiltreVue> TypesVue(TypeCompte? actif, int? total) =>
        DefinitionsTypes.Select(d => new FiltreVue(d.Code,
            d.Type is null && total is { } n ? $"{d.Libelle} · {Format.Entier(n)}" : d.Libelle, d.Type == actif)).ToList();

    private static IReadOnlyList<FiltreVue> StatutsVue(StatutCompte? actif) =>
        DefinitionsStatuts.Select(d => new FiltreVue(d.Code, d.Libelle, d.Statut == actif)).ToList();

    public static string LibelleStatut(StatutCompte s) => s switch
    {
        StatutCompte.Bloque => "Bloqué",
        StatutCompte.Cloture => "Clôturé",
        _ => "Actif"
    };

    public static StatutPastille Pastille(StatutCompte s) => s switch
    {
        StatutCompte.Bloque => StatutPastille.Erreur,
        StatutCompte.Cloture => StatutPastille.Contour,
        _ => StatutPastille.Ok
    };

    public static string Date(DateOnly d) => d.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);

    public static VueComptes Depuis(PortefeuilleComptes p, TypeCompte? type, StatutCompte? statut, string? texte, DateTimeOffset maintenant)
    {
        var r = p.Resume;
        var filtre = type is not null || statut is not null || texte is not null;
        var premier = (p.Page - 1) * p.Taille + 1;
        var dernier = premier + p.Comptes.Count - 1;
        var partEpargne = r.Comptes == 0 ? 0 : Math.Round(100m * r.Epargnes / r.Comptes, MidpointRounding.AwayFromZero);

        return new VueComptes
        {
            Type = type,
            Statut = statut,
            Texte = texte,
            Kpis =
            [
                new("COMPTES", Format.Entier(r.Comptes), "",
                    $"{Format.Entier(r.Courants)} courants · {Format.Entier(r.Professionnels)} pro", TendanceKpi.Neutre),
                new("ENCOURS", (r.Encours / 1_000_000m).ToString("0.0", Format.Nombres), " M FCFA", "tous comptes confondus", TendanceKpi.Neutre),
                new("ÉPARGNE", Format.Entier(r.Epargnes), "", $"{partEpargne.ToString("0", Format.Nombres)} % des comptes", TendanceKpi.Neutre),
                new("BLOQUÉS", Format.Entier(r.Bloques), "",
                    r.Bloques switch { 0 => "aucun compte à régulariser", 1 => "1 compte à régulariser", var n => $"{n} comptes à régulariser" },
                    r.Bloques > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            Types = TypesVue(type, r.Comptes),
            Statuts = StatutsVue(statut),
            Lignes = p.Comptes.Select(c => Ligne(c, maintenant)).ToList(),
            Decompte = p.Total switch
            {
                0 => filtre ? "0 compte correspondant" : "Aucun compte dans votre portefeuille",
                _ when filtre => $"Affichage {premier} – {dernier} sur {Format.Entier(p.Total)} {(p.Total == 1 ? "compte correspondant" : "comptes correspondants")}",
                _ => $"Affichage {premier} – {dernier} sur {Format.Entier(p.Total)} {(p.Total == 1 ? "compte" : "comptes")}"
            },
            TitreVide = statut == StatutCompte.Cloture && texte is null ? "Aucun compte clôturé" : "Aucun compte ne correspond",
            Pagination = p.Total == 0 ? null : new Pagination(p.Page, p.Taille, p.Total, n => Adresse(type, statut, texte, n)),
        };
    }

    public static VueComptes Erreur(ApiCoreException e, string reference, TypeCompte? type, StatutCompte? statut, string? texte) => new()
    {
        Type = type,
        Statut = statut,
        Texte = texte,
        Kpis = LibellesKpi.Select(l => new KpiClientsVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        Types = TypesVue(type, null),
        Statuts = StatutsVue(statut),
        MessageErreur = VueFicheClient.MessageErreur(e),
        ReferenceIncident = reference,
    };

    public static LigneCompteVue Ligne(CompteResume c, DateTimeOffset maintenant) => new(
        c.Numero, VueFicheClient.LibelleCompte(c.Type), c.Titulaire, c.NumeroClient, Format.Francs(c.Solde),
        LibelleStatut(c.Statut), Pastille(c.Statut),
        c.DerniereOperation is { } d ? Format.JourEtHeure(d, maintenant) : "—",
        Date(c.OuvertLe), LiensConseil.Compte(c.Numero));
}

/// <summary>Détail d'un compte, déjà mis en forme.</summary>
public sealed class VueCompte
{
    public const int MotifMin = 20;
    public const int MotifMax = 500;

    /// <summary>Identifiant du compte (Guid de l'API Core) : sert aux routes de blocage.</summary>
    public required Guid Id { get; init; }
    public required bool PeutBloquer { get; init; }
    public required bool PeutDebloquer { get; init; }

    public string Url => LiensConseil.Compte(Numero);

    /// <summary>« /Conseil/Comptes/CPT-0091?decision=bloquer » : ouvre la fenêtre de confirmation.</summary>
    public static string Adresse(string numero, DecisionCompte? decision = null) =>
        LiensConseil.Compte(numero) + (decision is { } d ? "?decision=" + CodeDecision(d) : "");

    public static string CodeDecision(DecisionCompte d) => d == DecisionCompte.Bloquer ? "bloquer" : "debloquer";

    /// <summary>« bloquer » / « debloquer » → décision ; toute autre valeur : aucune.</summary>
    public static DecisionCompte? LireDecision(string? code) => code switch
    {
        "bloquer" => DecisionCompte.Bloquer,
        "debloquer" => DecisionCompte.Debloquer,
        _ => null
    };

    public bool Autorise(DecisionCompte d) => d == DecisionCompte.Bloquer ? PeutBloquer : PeutDebloquer;

    public required string Numero { get; init; }
    public required string Libelle { get; init; }
    public required string Solde { get; init; }
    public required string TitreSolde { get; init; }
    public required PastilleVue Statut { get; init; }
    public required IReadOnlyList<InfoVue> Informations { get; init; }
    public required IReadOnlyList<InfoVue> Mouvements { get; init; }
    public required IReadOnlyList<OperationVue> Operations { get; init; }
    public string? Alerte { get; init; }

    public required Guid ClientId { get; init; }
    public required string Titulaire { get; init; }
    public required string Initiales { get; init; }
    public required string LigneTitulaire { get; init; }
    public required string NumeroClient { get; init; }
    public required string UrlFiche { get; init; }
    public required string UrlOuvrirCompte { get; init; }

    public static VueCompte Depuis(DetailCompte d, DateTimeOffset maintenant)
    {
        var c = d.Compte;
        var t = d.Titulaire;
        var credits = d.Operations.Where(o => o.Sens == SensMouvement.Credit).Sum(o => o.Montant);
        var debits = d.Operations.Where(o => o.Sens == SensMouvement.Debit).Sum(o => o.Montant);
        var jour = Format.EnAgence(maintenant);
        return new VueCompte
        {
            Id = c.Id,
            PeutBloquer = c.Statut == StatutCompte.Actif,
            PeutDebloquer = c.Statut == StatutCompte.Bloque,
            Numero = c.Numero,
            Libelle = VueFicheClient.LibelleCompte(c.Type),
            Solde = c.Solde.ToString("#,0", Format.Nombres),
            TitreSolde = $"SOLDE AU {jour.Day:00}/{jour.Month:00}/{jour.Year}",
            Statut = new(VueComptes.LibelleStatut(c.Statut), VueComptes.Pastille(c.Statut)),
            Informations =
            [
                new("Type", VueFicheClient.LibelleCompte(c.Type)),
                new("Devise", "FCFA (XOF)"),
                new("Ouvert le", VueComptes.Date(c.OuvertLe)),
                new("Statut", VueComptes.LibelleStatut(c.Statut)),
                new("Dernière opération", c.DerniereOperation is { } o ? Format.JourEtHeure(o, maintenant) : "aucune"),
            ],
            Mouvements =
            [
                new("Opérations récentes", Format.Entier(d.Operations.Count)),
                new("Crédits", "+" + Format.Francs(credits)),
                new("Débits", "−" + Format.Francs(debits)),
            ],
            Operations = d.Operations.Select(o => new OperationVue(o.Libelle, Format.JourEtHeure(o.Date, maintenant), o.Compte,
                (o.Sens == SensMouvement.Credit ? "+" : "−") + Format.Francs(o.Montant), o.Sens == SensMouvement.Credit)).ToList(),
            Alerte = c.Statut switch
            {
                StatutCompte.Bloque => "Compte bloqué : aucune opération n'est possible au guichet ni en ligne jusqu'à son déblocage.",
                StatutCompte.Cloture => "Compte clôturé : il reste consultable mais n'accepte plus d'opération.",
                _ => null
            },
            ClientId = t.Id,
            Titulaire = t.NomComplet,
            Initiales = Revendications.Initiales(t.NomComplet),
            NumeroClient = t.NumeroClient,
            LigneTitulaire = $"{t.NumeroClient} · {(t.Type == TypeClient.Professionnel ? "Professionnel" : "Particulier")} · {t.NombreComptes} {(t.NombreComptes == 1 ? "compte" : "comptes")}",
            UrlFiche = LiensConseil.FicheClient(t.Id),
            UrlOuvrirCompte = VueOuvertureCompte.Adresse(t.Id),
        };
    }
}
