using System.Globalization;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Journal;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.Supervision;

/// <summary>Adresses des pages du module, pour ne les écrire qu'à un seul endroit.</summary>
public static class LiensAdministration
{
    public const string TableauDeBord = "/Administration/TableauDeBord";
    public const string Journal = "/Administration/Journal";
    public const string Postes = "/Administration/Postes";
    public const string Parametres = "/Administration/Parametres";
}

public sealed record KpiAdminVue(string Libelle, string Valeur, string Unite, string Sous, TendanceKpi Tendance);

/// <param name="Poste">Nom configuré du poste, ou « poste non nommé ».</param>
public sealed record SessionVue(string Login, string Role, string Poste, string Adresse, bool Interne, string Ouverte, string Activite);

public sealed record LigneChiffreVue(string Libelle, string Valeur, bool Alerte = false);

public sealed record EchecVue(string Login, string Adresse, string Echecs, string Dernier);

/// <summary>Tableau de bord de l'administrateur (pas de maquette : DESIGN.md et État du jour), déjà mis en forme.</summary>
public sealed class VueTableauDeBordAdmin
{
    public string SousTitre { get; init; } = string.Empty;
    public IReadOnlyList<KpiAdminVue> Kpis { get; init; } = [];
    public IReadOnlyList<SessionVue> Sessions { get; init; } = [];
    public IReadOnlyList<LigneChiffreVue> Roles { get; init; } = [];
    public IReadOnlyList<LigneChiffreVue> Securite { get; init; } = [];
    public IReadOnlyList<LigneChiffreVue> Activite { get; init; } = [];
    public IReadOnlyList<EchecVue> Echecs { get; init; } = [];
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    private static readonly string[] LibellesKpi = ["EMPLOYÉS ACTIFS", "SESSIONS OUVERTES", "CONNEXIONS 24 H", "INCIDENTS 24 H"];

    public static string Nombre(int n, string mot) => $"{Format.Entier(n)} {mot}{(n > 1 ? "s" : "")}";

    public static string MessageErreurApi(ApiCoreException e) => e.EstIndisponible
        ? $"L'API Core ne répond pas ({e.CodeAffiche}). Réessayez dans quelques instants."
        : $"L'API Core a refusé la demande ({e.CodeAffiche}).";

    /// <summary>« il y a 3 min », « il y a 2 h 05 », « à l'instant ».</summary>
    public static string IlYA(DateTimeOffset quand, DateTimeOffset maintenant)
    {
        var d = maintenant - quand;
        if (d < TimeSpan.FromMinutes(1)) return "à l'instant";
        if (d < TimeSpan.FromHours(1)) return $"il y a {(int)d.TotalMinutes} min";
        return $"il y a {(int)d.TotalHours} h {d.Minutes:00}";
    }

    public static string LibelleRole(string role) => RolesApi.Libelle(role);

    public static SessionVue Session(SessionOuverte s, ConfigurationPostes postes, DateTimeOffset maintenant) => new(
        s.Login, LibelleRole(s.Role), postes.NomDe(s.AdresseIp) ?? "poste non nommé", s.AdresseIp, postes.EstInterne(s.AdresseIp),
        "depuis " + Format.EnAgence(s.OuverteLe).ToString("HH\\:mm", CultureInfo.InvariantCulture), IlYA(s.DerniereActivite, maintenant));

    public static VueTableauDeBordAdmin Depuis(StatistiquesAdmin st, IReadOnlyList<SessionOuverte> sessions, IReadOnlyList<EchecConnexion> echecs,
        ConfigurationPostes postes, DateTimeOffset maintenant)
    {
        var s = st.Securite;
        var incidents = s.ConnexionsEchouees + s.JetonsRefuses + s.AccesInterdits + s.LimitesAtteintes + s.ErreursServeur;
        var postesDistincts = sessions.Select(x => x.AdresseIp).Distinct().Count();
        var horsReseau = sessions.Count(x => !postes.EstInterne(x.AdresseIp));
        return new VueTableauDeBordAdmin
        {
            SousTitre = $"Données de l'API Core à {Format.EnAgence(st.GenereLe).ToString("HH\\:mm", CultureInfo.InvariantCulture)} · sécurité sur les 24 dernières heures.",
            Kpis =
            [
                new("EMPLOYÉS ACTIFS", Format.Entier(st.EmployesActifs), "", $"sur {Format.Entier(st.EmployesTotal)} · {Nombre(st.MotsDePasseProvisoires, "mot")} de passe provisoire{(st.MotsDePasseProvisoires > 1 ? "s" : "")}", TendanceKpi.Neutre),
                new("SESSIONS OUVERTES", Format.Entier(sessions.Count), "",
                    sessions.Count == 0 ? "aucune session" : horsReseau > 0 ? $"{Nombre(horsReseau, "poste")} hors réseau interne" : $"sur {Nombre(postesDistincts, "poste")}",
                    horsReseau > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("CONNEXIONS 24 H", Format.Entier(s.ConnexionsReussies), "", s.ConnexionsEchouees == 0 ? "aucun échec" : Nombre(s.ConnexionsEchouees, "échec"), TendanceKpi.Neutre),
                new("INCIDENTS 24 H", Format.Entier(incidents), "", incidents == 0 ? "rien à signaler" : $"{Nombre(s.AccesInterdits, "accès interdit")} · {Nombre(s.LimitesAtteintes, "limite")}",
                    incidents > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            Sessions = sessions.Select(x => Session(x, postes, maintenant)).ToList(),
            Roles = st.ParRole.Select(r => new LigneChiffreVue(LibelleRole(r.Role), $"{Format.Entier(r.Actifs)} actifs sur {Format.Entier(r.Total)}")).ToList(),
            Securite =
            [
                new("Connexions réussies", Format.Entier(s.ConnexionsReussies)),
                new("Connexions échouées", Format.Entier(s.ConnexionsEchouees), s.ConnexionsEchouees > 0),
                new("Jetons refusés", Format.Entier(s.JetonsRefuses), s.JetonsRefuses > 0),
                new("Accès interdits", Format.Entier(s.AccesInterdits), s.AccesInterdits > 0),
                new("Limites de débit atteintes", Format.Entier(s.LimitesAtteintes), s.LimitesAtteintes > 0),
                new("Erreurs du serveur", Format.Entier(s.ErreursServeur), s.ErreursServeur > 0),
            ],
            Activite =
            [
                new("Clients actifs", $"{Format.Entier(st.ClientsActifs)} sur {Format.Entier(st.ClientsTotal)}"),
                new("Comptes bloqués", $"{Format.Entier(st.ComptesBloques)} sur {Format.Entier(st.ComptesTotal)}"),
                .. st.ParDevise.Select(d => new LigneChiffreVue($"Encours {d.Code}", $"{Format.Millions(d.Encours)} · {Nombre(d.Comptes, "compte")}")),
                new("Transactions en attente", Format.Entier(st.TransactionsEnAttente), st.TransactionsEnAttente > 0),
                new("Saisies aujourd'hui", Format.Entier(st.TransactionsSaisiesAujourdhui)),
            ],
            Echecs = echecs.Take(5).Select(e => new EchecVue(Masquage.Texte(e.Login), e.AdresseIp, Nombre(e.Echecs, "échec"), Format.JourEtHeure(e.Dernier, maintenant))).ToList(),
        };
    }

    public static VueTableauDeBordAdmin Erreur(ApiCoreException e, string reference) => new()
    {
        Kpis = LibellesKpi.Select(l => new KpiAdminVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        MessageErreur = MessageErreurApi(e),
        ReferenceIncident = reference,
    };
}
