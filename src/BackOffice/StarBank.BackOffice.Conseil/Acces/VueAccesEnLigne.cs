using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Acces;

public sealed record DemandeVue(Guid Id, string Initiales, string Nom, string Numero, string Ligne, PastilleVue Identite, string UrlActiver, string UrlRefuser);

public sealed record LigneAccesVue(Guid ClientId, string Initiales, string Nom, string Type, string Numero, PastilleVue Etat,
    string DerniereConnexion, string DoubleAuthentification, string Action, string UrlAction, bool Geler, string UrlFiche);

/// <summary>Décision ouverte dans la fenêtre de confirmation.</summary>
public enum ActionAcces { Activer, Refuser, Geler, Reactiver }

/// <summary>Fenêtre de confirmation, déjà rédigée.</summary>
public sealed record FenetreAccesVue(
    ActionAcces Action, Guid Cible, string Nom, string Numero, string Titre, string Texte, string Confirmation,
    string Bouton, bool Danger, string Placeholder, string Handler, string NomCible, string Code);

/// <summary>Écran « Accès en ligne » (pas de maquette : DESIGN.md, Liste-clients et Transactions en attente), déjà mis en forme.</summary>
public sealed class VueAccesEnLigne
{
    public const int TaillePage = 8;
    public const int MotifMin = VueFicheClient.MotifMin;
    public const int MotifMax = VueFicheClient.MotifMax;

    public required FiltreAcces Filtre { get; init; }
    public required string? Texte { get; init; }
    public required int Page { get; init; }
    public IReadOnlyList<KpiClientsVue> Kpis { get; init; } = [];
    public IReadOnlyList<FiltreVue> Onglets { get; init; } = [];
    public IReadOnlyList<DemandeVue> Demandes { get; init; } = [];
    public string TitreDemandes { get; init; } = "Demandes en attente";
    public IReadOnlyList<LigneAccesVue> Lignes { get; init; } = [];
    public string Decompte { get; init; } = string.Empty;
    public string TitreVide { get; init; } = string.Empty;
    public Pagination? Pagination { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    /// <summary>Adresse de la liste affichée (retour après une décision, Réessayer, fermeture de la fenêtre).</summary>
    public string Url => Adresse(Filtre, Texte, Page);

    public static FiltreAcces LireFiltre(string? code) => code == "geles" ? FiltreAcces.Geles : FiltreAcces.Actifs;
    public static string Code(FiltreAcces f) => f == FiltreAcces.Geles ? "geles" : "actifs";

    public static ActionAcces? LireAction(string? code) => code switch
    {
        "activer" => ActionAcces.Activer,
        "refuser" => ActionAcces.Refuser,
        "geler" => ActionAcces.Geler,
        "reactiver" => ActionAcces.Reactiver,
        _ => null
    };

    public static string Code(ActionAcces a) => a switch
    {
        ActionAcces.Activer => "activer",
        ActionAcces.Refuser => "refuser",
        ActionAcces.Geler => "geler",
        _ => "reactiver"
    };

    /// <summary>« /Conseil/AccesEnLigne?etat=geles&amp;q=bello&amp;p=2 », sans les valeurs par défaut, et la fenêtre éventuelle.</summary>
    public static string Adresse(FiltreAcces filtre, string? texte, int page, (string Nom, Guid Id, ActionAcces Action)? fenetre = null)
    {
        var p = new List<string>();
        if (filtre != FiltreAcces.Actifs) p.Add("etat=" + Code(filtre));
        if (!string.IsNullOrEmpty(texte)) p.Add("q=" + Uri.EscapeDataString(texte));
        if (page > 1) p.Add("p=" + page);
        if (fenetre is { } f) { p.Add($"{f.Nom}={f.Id}"); p.Add("decision=" + Code(f.Action)); }
        return p.Count == 0 ? LiensConseil.AccesEnLigne : LiensConseil.AccesEnLigne + "?" + string.Join('&', p);
    }

    public static VueAccesEnLigne Depuis(PortefeuilleAcces a, FiltreAcces filtre, string? texte, DateTimeOffset maintenant)
    {
        var premier = (a.Page - 1) * a.Taille + 1;
        var dernier = premier + a.Acces.Count - 1;
        var mot = filtre == FiltreAcces.Geles ? ("accès gelé", "accès gelés") : ("accès actif", "accès actifs");
        var n = a.Demandes.Count;
        return new VueAccesEnLigne
        {
            Filtre = filtre,
            Texte = texte,
            Page = a.Page,
            Kpis =
            [
                new("ACCÈS ACTIFS", Format.Entier(a.Actifs), "", "clients connectés à l'espace en ligne", TendanceKpi.Neutre),
                new("ACCÈS GELÉS", Format.Entier(a.Geles), "", a.Geles switch { 0 => "aucun accès bloqué", 1 => "1 accès bloqué", var g => $"{g} accès bloqués" },
                    a.Geles > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("DEMANDES EN ATTENTE", Format.Entier(n), "", n switch { 0 => "aucune demande à traiter", 1 => "1 demande à traiter", _ => $"{n} demandes à traiter" },
                    n > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            Onglets =
            [
                new("actifs", $"Actifs · {Format.Entier(a.Actifs)}", filtre == FiltreAcces.Actifs),
                new("geles", $"Gelés · {Format.Entier(a.Geles)}", filtre == FiltreAcces.Geles),
            ],
            TitreDemandes = n switch { 0 => "Demandes en attente", 1 => "1 demande en attente", _ => $"{n} demandes en attente" },
            Demandes = a.Demandes.Select(d => new DemandeVue(d.Id, Revendications.Initiales(d.Client.NomComplet), d.Client.NomComplet, d.Client.NumeroClient,
                $"Reçue {Format.Quand(d.Recue, maintenant)} · {d.Canal}",
                d.IdentiteVerifiee ? new PastilleVue("Identité vérifiée", StatutPastille.Info) : new PastilleVue("Identité à vérifier", StatutPastille.Attente),
                Adresse(filtre, texte, a.Page, ("demande", d.Id, ActionAcces.Activer)),
                Adresse(filtre, texte, a.Page, ("demande", d.Id, ActionAcces.Refuser)))).ToList(),
            Lignes = a.Acces.Select(x => Ligne(x, filtre, texte, a.Page, maintenant)).ToList(),
            Decompte = a.Total switch
            {
                0 => $"0 {mot.Item1}",
                _ => $"Affichage {premier} – {dernier} sur {Format.Entier(a.Total)} {(a.Total == 1 ? mot.Item1 : mot.Item2)}"
            },
            TitreVide = texte is not null ? "Aucun client ne correspond" : filtre == FiltreAcces.Geles ? "Aucun accès gelé" : "Aucun accès actif",
            Pagination = a.Total == 0 ? null : new Pagination(a.Page, a.Taille, a.Total, p => Adresse(filtre, texte, p)),
        };
    }

    public static VueAccesEnLigne Erreur(ApiCoreException e, string reference, FiltreAcces filtre, string? texte, int page) => new()
    {
        Filtre = filtre,
        Texte = texte,
        Page = page,
        Kpis = new[] { "ACCÈS ACTIFS", "ACCÈS GELÉS", "DEMANDES EN ATTENTE" }
            .Select(l => new KpiClientsVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        Onglets =
        [
            new("actifs", "Actifs", filtre == FiltreAcces.Actifs),
            new("geles", "Gelés", filtre == FiltreAcces.Geles),
        ],
        MessageErreur = VueFicheClient.MessageErreur(e),
        ReferenceIncident = reference,
    };

    private static LigneAccesVue Ligne(AccesResume x, FiltreAcces filtre, string? texte, int page, DateTimeOffset maintenant)
    {
        var c = x.Client;
        var geler = c.Acces == AccesEnLigne.Actif;
        return new LigneAccesVue(c.Id, Revendications.Initiales(c.NomComplet), c.NomComplet,
            c.Type == TypeClient.Professionnel ? "Professionnel" : "Particulier", c.NumeroClient, VueFicheClient.Acces(c.Acces),
            x.DerniereConnexion is { } d ? Format.JourEtHeure(d, maintenant) : "jamais",
            x.DoubleAuthentification ? "oui" : "non",
            geler ? "Geler" : "Réactiver",
            Adresse(filtre, texte, page, ("client", c.Id, geler ? ActionAcces.Geler : ActionAcces.Reactiver)),
            geler, LiensConseil.FicheClient(c.Id));
    }

    /// <summary>Fenêtre d'une demande de la liste ; null si la demande n'y est plus (déjà traitée).</summary>
    public FenetreAccesVue? FenetreDemande(Guid id, ActionAcces action)
    {
        if (action is not (ActionAcces.Activer or ActionAcces.Refuser)) return null;
        var d = Demandes.FirstOrDefault(x => x.Id == id);
        if (d is null) return null;
        return action == ActionAcces.Activer
            ? new(action, id, d.Nom, d.Numero, "Activer l'accès en ligne",
                d.Identite.Statut == StatutPastille.Info
                    ? "Un code d'activation à usage unique part par SMS au numéro de la fiche. Le client choisit ensuite son mot de passe."
                    : "L'identité de ce client n'est pas encore vérifiée : vérifiez sa pièce en agence avant d'activer l'accès.",
                $"Je confirme l'activation de l'accès en ligne de {d.Nom}", "Activer l'accès", false,
                "Ex. demande faite depuis l'application, identité vérifiée en agence", "Demande", "demande", Code(action))
            : new(action, id, d.Nom, d.Numero, "Refuser la demande",
                "Le client est prévenu par SMS que sa demande est refusée ; il pourra en refaire une en agence.",
                $"Je confirme le refus de la demande de {d.Nom}", "Refuser la demande", true,
                "Ex. le client ne s'est pas présenté pour la vérification d'identité", "Demande", "demande", Code(action));
    }

    /// <summary>Fenêtre de gel ou de réactivation d'un client de la page ; null s'il n'y est pas ou si l'action ne correspond plus.</summary>
    public FenetreAccesVue? FenetreAcces(Guid client, ActionAcces action)
    {
        var l = Lignes.FirstOrDefault(x => x.ClientId == client);
        if (l is null || (action == ActionAcces.Geler) != l.Geler || action is not (ActionAcces.Geler or ActionAcces.Reactiver)) return null;
        return action == ActionAcces.Geler
            ? new(action, client, l.Nom, l.Numero, "Geler l'accès en ligne",
                "Le client ne pourra plus se connecter à son espace en ligne jusqu'à la réactivation.",
                $"Je confirme le gel de l'accès en ligne de {l.Nom}", "Geler l'accès", true,
                "Ex. perte du téléphone signalée par le client à l'agence", "Acces", "client", Code(action))
            : new(action, client, l.Nom, l.Numero, "Réactiver l'accès en ligne",
                "Le client pourra de nouveau se connecter à son espace en ligne.",
                $"Je confirme la réactivation de l'accès en ligne de {l.Nom}", "Réactiver l'accès", false,
                "Ex. téléphone retrouvé, identité vérifiée au guichet", "Acces", "client", Code(action));
    }

    public static string Toast(ActionAcces a, ResultatAcces r) => r == ResultatAcces.SansEffet
        ? a is ActionAcces.Activer or ActionAcces.Refuser
            ? "Aucun changement : la demande avait déjà été traitée."
            : "Aucun changement : l'accès en ligne avait déjà été modifié."
        : a switch
        {
            ActionAcces.Activer => "Accès en ligne activé · code envoyé par SMS, motif enregistré dans le journal d'audit",
            ActionAcces.Refuser => "Demande refusée · motif enregistré dans le journal d'audit",
            ActionAcces.Geler => "Accès en ligne gelé · motif enregistré dans le journal d'audit",
            _ => "Accès en ligne réactivé · motif enregistré dans le journal d'audit"
        };
}
