using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Journal;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;

namespace StarBank.BackOffice.Conseil.Clients;

public enum FiltreOperations { Toutes, Credits, Debits }

public sealed record PastilleVue(string Libelle, StatutPastille Statut);

public sealed record CompteVue(string Libelle, string Numero, string Meta, string Solde, string Href);

public sealed record OngletVue(string Libelle, string Url, bool Actif);

public sealed record OperationVue(string Libelle, string Quand, string Compte, string Montant, bool Credit);

public sealed record InfoVue(string Terme, string Valeur);

public sealed record EvenementVue(string Action, string Meta, bool Sensible);

/// <summary>Fiche client (Fiche-client.dc.html), déjà mise en forme : la vue ne calcule rien.</summary>
public sealed class VueFicheClient
{
    public const int OperationsAffichees = 6;
    public const int EvenementsAffiches = 4;
    public const int MotifMin = 20;
    public const int MotifMax = 500;

    public required Guid Id { get; init; }
    public required string Nom { get; init; }
    public required string Initiales { get; init; }
    public required string Numero { get; init; }
    public required string SousTitre { get; init; }
    public required IReadOnlyList<PastilleVue> Pastilles { get; init; }

    public required string TitreEncours { get; init; }
    public required string Encours { get; init; }
    public required IReadOnlyList<CompteVue> Comptes { get; init; }

    public required FiltreOperations Filtre { get; init; }
    public required IReadOnlyList<OngletVue> Onglets { get; init; }
    public required IReadOnlyList<OperationVue> Operations { get; init; }
    public required string AucuneOperation { get; init; }

    public required PastilleVue EtatAcces { get; init; }
    public required IReadOnlyList<InfoVue> DetailsAcces { get; init; }
    public required bool PeutGeler { get; init; }
    public required bool PeutReactiver { get; init; }

    /// <summary>Sans accès en ligne : une demande peut être créée en agence.</summary>
    public required bool PeutDemanderAcces { get; init; }

    public required IReadOnlyList<InfoVue> Informations { get; init; }

    /// <summary>Téléphone masqué (« +229 01 •• •• •• 12 ») : destinataire du nouveau code.</summary>
    public required string TelephoneMasque { get; init; }

    /// <summary>Adresse e-mail masquée, celle qui reçoit le code d'accès en ligne.</summary>
    public required string CourrielMasque { get; init; }
    public required IReadOnlyList<EvenementVue> Journal { get; init; }

    public string Url => Adresse(Id, Filtre);

    /// <summary>Fenêtre « Envoyer un nouveau code » (?fenetre=code).</summary>
    public string UrlNouveauCode => Adresse(Id, Filtre) + (Filtre == FiltreOperations.Toutes ? "?" : "&") + "fenetre=" + FenetreCode;

    public const string FenetreCode = "code";

    /// <summary>Fenêtre « Créer une demande d'accès » (?fenetre=demande).</summary>
    public string UrlDemandeAcces => Adresse(Id, Filtre) + (Filtre == FiltreOperations.Toutes ? "?" : "&") + "fenetre=" + FenetreDemande;

    public const string FenetreDemande = "demande";

    private static readonly (FiltreOperations Filtre, string Code, string Libelle)[] Definitions =
    [
        (FiltreOperations.Toutes, "toutes", "Toutes"),
        (FiltreOperations.Credits, "credits", "Crédits"),
        (FiltreOperations.Debits, "debits", "Débits"),
    ];

    /// <summary>Valeur de l'adresse → filtre ; toute autre valeur donne « Toutes ».</summary>
    public static FiltreOperations LireFiltre(string? code) =>
        Definitions.FirstOrDefault(d => d.Code == code, Definitions[0]).Filtre;

    /// <summary>« /Conseil/Clients/{id}?ops=credits », sans la valeur par défaut.</summary>
    public static string Adresse(Guid id, FiltreOperations filtre, DecisionAcces? decision = null)
    {
        var parametres = new List<string>();
        if (filtre != FiltreOperations.Toutes) parametres.Add("ops=" + Definitions.First(d => d.Filtre == filtre).Code);
        if (decision is { } d) parametres.Add("decision=" + CodeDecision(d));
        var url = LiensConseil.FicheClient(id);
        return parametres.Count == 0 ? url : url + "?" + string.Join('&', parametres);
    }

    public static string CodeDecision(DecisionAcces d) => d == DecisionAcces.Geler ? "geler" : "reactiver";

    /// <summary>« geler » / « reactiver » → décision ; toute autre valeur : aucune.</summary>
    public static DecisionAcces? LireDecision(string? code) => code switch
    {
        "geler" => DecisionAcces.Geler,
        "reactiver" => DecisionAcces.Reactiver,
        _ => null
    };

    /// <summary>Motif nettoyé : espaces de début et de fin retirés, null si vide.</summary>
    public static string? NettoyerMotif(string? motif) => string.IsNullOrWhiteSpace(motif) ? null : motif.Trim();

    private static string Date(DateOnly d) => d.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);

    public static string LibelleCompte(TypeCompte t) => t switch
    {
        TypeCompte.Epargne => "Épargne",
        TypeCompte.Professionnel => "Compte professionnel",
        _ => "Compte courant"
    };

    private static string Statut(StatutCompte s) => s switch
    {
        StatutCompte.Bloque => "Bloqué",
        StatutCompte.Cloture => "Clôturé",
        _ => "Actif"
    };

    public static PastilleVue Acces(AccesEnLigne a) => a switch
    {
        AccesEnLigne.Actif => new("Actif", StatutPastille.Ok),
        AccesEnLigne.Gele => new("Gelé", StatutPastille.Erreur),
        _ => new("Sans accès", StatutPastille.Contour)
    };

    public static VueFicheClient Depuis(FicheClient f, FiltreOperations filtre, DateTimeOffset maintenant)
    {
        var c = f.Client;
        var ops = f.Operations
            .Where(o => filtre switch
            {
                FiltreOperations.Credits => o.Sens == SensMouvement.Credit,
                FiltreOperations.Debits => o.Sens == SensMouvement.Debit,
                _ => true
            })
            .Take(OperationsAffichees)
            .Select(o => new OperationVue(o.Libelle, Format.JourEtHeure(o.Date, maintenant), o.Compte,
                (o.Sens == SensMouvement.Credit ? "+" : "−") + Format.Francs(o.Montant), o.Sens == SensMouvement.Credit))
            .ToList();

        var acces = f.Acces;
        var details = new List<InfoVue>();
        if (acces.ActiveLe is { } activeLe) details.Add(new("Activé le", Date(activeLe)));
        if (acces.Etat != AccesEnLigne.SansAcces)
        {
            details.Add(new("Dernière connexion", acces.DerniereConnexion is { } d ? Format.JourEtHeure(d, maintenant) : "jamais"));
            details.Add(new("Double authentification", acces.DoubleAuthentification ? "oui" : "non"));
        }

        var pastilleAcces = acces.Etat switch
        {
            AccesEnLigne.Actif => new PastilleVue("Accès en ligne actif", StatutPastille.Ok),
            AccesEnLigne.Gele => new PastilleVue("Accès en ligne gelé", StatutPastille.Erreur),
            _ => new PastilleVue("Sans accès en ligne", StatutPastille.Contour)
        };

        return new VueFicheClient
        {
            Id = c.Id,
            Nom = c.NomComplet,
            Initiales = Revendications.Initiales(c.NomComplet),
            Numero = c.NumeroClient,
            SousTitre = $"{(c.Type == TypeClient.Professionnel ? "Professionnel" : "Particulier")} · client depuis {Format.Mois[f.ClientDepuis.Month - 1]} {f.ClientDepuis.Year}",
            Pastilles =
            [
                pastilleAcces,
                f.IdentiteVerifieeLe is null ? new("Identité à vérifier", StatutPastille.Attente) : new("Identité vérifiée", StatutPastille.Info),
            ],
            TitreEncours = $"ENCOURS TOTAL · {f.Comptes.Count} {(f.Comptes.Count == 1 ? "COMPTE" : "COMPTES")}",
            Encours = f.Comptes.Sum(x => x.Solde).ToString("#,0", Format.Nombres),
            Comptes = f.Comptes.Select(x => new CompteVue(LibelleCompte(x.Type), x.Numero,
                $"{Statut(x.Statut)} · ouvert le {Date(x.OuvertLe)}", Format.Francs(x.Solde),
                LiensConseil.Compte(x.Numero))).ToList(),
            Filtre = filtre,
            Onglets = Definitions.Select(d => new OngletVue(d.Libelle, Adresse(c.Id, d.Filtre), d.Filtre == filtre)).ToList(),
            Operations = ops,
            AucuneOperation = filtre switch
            {
                FiltreOperations.Credits => "Aucun crédit récent.",
                FiltreOperations.Debits => "Aucun débit récent.",
                _ => "Aucune opération récente."
            },
            EtatAcces = Acces(acces.Etat),
            DetailsAcces = details,
            PeutGeler = acces.Etat == AccesEnLigne.Actif,
            PeutReactiver = acces.Etat == AccesEnLigne.Gele,
            PeutDemanderAcces = acces.Etat == AccesEnLigne.SansAcces,
            Informations =
            [
                new("Téléphone", Masquage.Telephone(f.Coordonnees.Telephone)),
                new("E-mail", Masquage.Email(f.Coordonnees.Email)),
                new("Adresse", f.Coordonnees.Adresse),
                new("Pièce d'identité", f.IdentiteVerifieeLe is { } v ? $"Vérifiée le {Date(v)}" : "À vérifier"),
                new("Conseiller référent", f.ConseillerReferent),
            ],
            TelephoneMasque = Masquage.Telephone(f.Coordonnees.Telephone),
            CourrielMasque = Masquage.Email(f.Coordonnees.Email),
            Journal = f.Journal.Take(EvenementsAffiches)
                .Select(j => new EvenementVue(j.Action, $"{Format.JourEtHeure(j.Quand, maintenant)} · {j.Auteur}", j.Sensible))
                .ToList(),
        };
    }

    /// <summary>
    /// Un refus métier (403, 422) montre le détail de l'API, écrit pour l'employé (« aucun code n'est envoyé avant le… ») ;
    /// les autres erreurs, un message générique.
    /// </summary>
    public static string MessageErreur(ApiCoreException e) => e switch
    {
        { EstIndisponible: true } => $"L'API Core ne répond pas ({e.CodeAffiche}). Vos données ne sont pas perdues.",
        { EstRefusMetier: true, Probleme.Detail: { Length: > 0 } detail } => $"{detail} ({e.CodeAffiche})",
        _ => $"L'API Core a refusé la demande ({e.CodeAffiche}). Vos données ne sont pas perdues.",
    };
}
