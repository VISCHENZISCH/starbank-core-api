using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Administration.Supervision;

/// <param name="Code">Valeur de ?de= : identifiant de l'employé, ou « aucun » pour les clients sans conseiller.</param>
/// <param name="HrefDonner">Nul s'il n'y a rien à donner, ou personne d'autre pour recevoir.</param>
public sealed record LignePortefeuilleVue(string Code, string Nom, string Detail, string Statut, StatutPastille Pastille, int Clients,
    string ClientsAffiches, string? HrefDonner);

public sealed record DestinataireVue(Guid Id, string Nom, string Clients);

/// <summary>Écran « Portefeuilles » : qui suit combien de clients, et la fenêtre pour les donner à un autre conseiller.</summary>
public sealed class VuePortefeuilles
{
    public const string UrlBase = LiensAdministration.Portefeuilles;
    public const string CodeAucun = "aucun";
    public const int MotifMin = 20;
    public const int MotifMax = 500;

    public IReadOnlyList<KpiAdminVue> Kpis { get; init; } = [];
    public IReadOnlyList<LignePortefeuilleVue> Lignes { get; init; } = [];
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }
    public bool EnErreur => MessageErreur is not null;

    private IReadOnlyList<PortefeuilleConseiller> Conseillers { get; init; } = [];

    public static string Adresse(string code) => $"{UrlBase}?de={code}";

    /// <summary>« 1 client », « 248 clients ».</summary>
    public static string Nombre(int n) => $"{Format.Entier(n)} {(n > 1 ? "clients" : "client")}";

    /// <summary>Conseillers actifs qui peuvent recevoir les clients de cette ligne, les moins chargés d'abord.</summary>
    public IReadOnlyList<DestinataireVue> Destinataires(string code) =>
        Conseillers.Where(p => p.EmployeId.ToString() != code).OrderBy(p => p.Clients).ThenBy(p => p.Nom, StringComparer.CurrentCulture)
            .Select(p => new DestinataireVue(p.EmployeId, p.Nom, p.Clients == 0 ? "aucun client" : Nombre(p.Clients))).ToList();

    public static VuePortefeuilles Depuis(RepartitionClients r)
    {
        var actifs = r.Portefeuilles.Where(p => p.ConseillerActif).ToList();
        var orphelins = r.Portefeuilles.Where(p => !p.ConseillerActif).Sum(p => p.Clients);
        string? Href(string code, int clients) => clients > 0 && actifs.Any(a => a.EmployeId.ToString() != code) ? Adresse(code) : null;

        var lignes = r.Portefeuilles
            .OrderBy(p => p.ConseillerActif)
            .Select(p =>
            {
                var (statut, pastille) = p.ConseillerActif ? ("Conseiller actif", StatutPastille.Ok)
                    : p.Actif ? ("N'est plus conseiller", StatutPastille.Attente) : ("Compte désactivé", StatutPastille.Erreur);
                var code = p.EmployeId.ToString();
                return new LignePortefeuilleVue(code, p.Nom, $"{p.Matricule} · {p.Login}", statut, pastille, p.Clients, Format.Entier(p.Clients), Href(code, p.Clients));
            }).ToList();
        if (r.SansConseiller > 0)
            lignes.Insert(0, new LignePortefeuilleVue(CodeAucun, "Sans conseiller", "Créés par un administrateur", "Personne ne les suit",
                StatutPastille.Attente, r.SansConseiller, Format.Entier(r.SansConseiller), Href(CodeAucun, r.SansConseiller)));

        return new VuePortefeuilles
        {
            Conseillers = actifs,
            Lignes = lignes,
            Kpis =
            [
                new("CONSEILLERS ACTIFS", Format.Entier(actifs.Count), "", "peuvent suivre des clients", TendanceKpi.Neutre),
                new("CLIENTS SUIVIS", Format.Entier(actifs.Sum(p => p.Clients)), "", "par un conseiller actif", TendanceKpi.Neutre),
                new("CLIENTS À REPRENDRE", Format.Entier(orphelins), "", orphelins == 0 ? "aucun départ en attente" : "leur conseiller est parti",
                    orphelins > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("SANS CONSEILLER", Format.Entier(r.SansConseiller), "", r.SansConseiller == 0 ? "tous sont attribués" : "à attribuer",
                    r.SansConseiller > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
        };
    }

    public static VuePortefeuilles Erreur(ApiCoreException e, string reference) => new()
    {
        Kpis = new[] { "CONSEILLERS ACTIFS", "CLIENTS SUIVIS", "CLIENTS À REPRENDRE", "SANS CONSEILLER" }
            .Select(l => new KpiAdminVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        MessageErreur = VueTableauDeBordAdmin.MessageErreurApi(e),
        ReferenceIncident = reference,
    };
}
