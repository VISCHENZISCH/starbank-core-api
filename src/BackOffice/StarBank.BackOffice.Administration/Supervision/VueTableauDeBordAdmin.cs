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
    public const string VerifierExport = "/Administration/VerifierExport";
    public const string Postes = "/Administration/Postes";
    public const string Parametres = "/Administration/Parametres";
}

public sealed record KpiAdminVue(string Libelle, string Valeur, string Unite, string Sous, TendanceKpi Tendance, int? Jauge = null);

/// <param name="Poste">Nom configuré du poste, ou « poste inconnu » (<see cref="PosteInconnu"/> vrai : l'écran le met en évidence).</param>
/// <param name="Courante">Session de l'administrateur qui regarde l'écran : elle ne se ferme pas d'ici.</param>
/// <param name="Soi">Session de l'administrateur lui-même (la courante ou une autre) : ses sessions ne se révoquent pas d'ici.</param>
/// <param name="SessionsDeLEmploye">Sessions ouvertes de cet employé dans la liste : celles que la révocation fermera.</param>
public sealed record SessionVue(Guid Id, Guid EmployeId, string Login, string Initiales, string Role, string Poste, bool PosteInconnu, string Adresse, bool Interne,
    string Ouverte, string Activite, bool Courante, bool Soi, int SessionsDeLEmploye);

public sealed record LigneChiffreVue(string Libelle, string Valeur, bool Alerte = false);

public sealed record EchecVue(string Login, bool Inexistant, string Echecs, string Dernier);

public sealed record EchecAdresseVue(string Adresse, string Poste, bool PosteInconnu, string Echecs, string Bloquees, string Logins, string Dernier);

/// <summary>Tableau de bord de l'administrateur (pas de maquette : DESIGN.md et État du jour), déjà mis en forme.</summary>
public sealed class VueTableauDeBordAdmin
{
    public string SousTitre { get; init; } = string.Empty;
    public IReadOnlyList<KpiAdminVue> Kpis { get; init; } = [];
    public IReadOnlyList<SessionVue> Sessions { get; init; } = [];
    /// <summary>Nulle quand le journal n'a pas pu être lu : le reste du tableau de bord s'affiche quand même.</summary>
    public ChaleurVue? Chaleur { get; init; }
    public AnneauVue? Transactions { get; init; }
    public IReadOnlyList<EffectifVue> Effectifs { get; init; } = [];
    public IReadOnlyList<EncoursVue> Encours { get; init; } = [];
    public IReadOnlyList<MesureVue> Mesures { get; init; } = [];
    public string SaisiesDuJour { get; init; } = string.Empty;
    /// <summary>Part des connexions réussies ; nulle sans aucune connexion.</summary>
    public int? PartReussies { get; init; }
    public IReadOnlyList<LigneChiffreVue> Securite { get; init; } = [];
    public IReadOnlyList<EchecVue> Echecs { get; init; } = [];
    public IReadOnlyList<EchecAdresseVue> EchecsAdresses { get; init; } = [];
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

    /// <summary>« conseiller.02 » : C2 ; « admin » : AD.</summary>
    public static string InitialesDe(string login)
    {
        var chiffres = login.TrimEnd().LastOrDefault(char.IsDigit);
        var debut = login.Length == 0 ? "?" : login[..1].ToUpperInvariant();
        return chiffres != default ? debut + chiffres : login.Length > 1 ? login[..2].ToUpperInvariant() : debut;
    }

    public static string LibelleRole(string role) => RolesApi.Libelle(role);

    public static SessionVue Session(SessionOuverte s, ConfigurationPostes postes, DateTimeOffset maintenant, bool soi = false, int sessionsDeLEmploye = 1) => new(
        s.Id, s.EmployeId, s.Login, InitialesDe(s.Login), LibelleRole(s.Role), postes.NomAffiche(s.AdresseIp), postes.NomDe(s.AdresseIp) is null, s.AdresseIp, postes.EstInterne(s.AdresseIp),
        "depuis " + Format.EnAgence(s.OuverteLe).ToString("HH\\:mm", CultureInfo.InvariantCulture), IlYA(s.DerniereActivite, maintenant), s.Courante,
        soi || s.Courante, sessionsDeLEmploye);

    /// <param name="moi">Employé connecté au back-office : ses lignes ne proposent pas la révocation (il serait déconnecté).</param>
    public static VueTableauDeBordAdmin Depuis(StatistiquesAdmin st, IReadOnlyList<SessionOuverte> sessions, EchecsConnexion echecs,
        ConfigurationPostes postes, DateTimeOffset maintenant, Guid? moi = null, PageAudit? sensibles = null)
    {
        var courant = sessions.FirstOrDefault(x => x.Courante)?.EmployeId;
        var parEmploye = sessions.GroupBy(x => x.EmployeId).ToDictionary(g => g.Key, g => g.Count());
        var s = st.Securite;
        var incidents = s.ConnexionsEchouees + s.JetonsRefuses + s.AccesInterdits + s.LimitesAtteintes + s.ErreursServeur;
        var postesDistincts = sessions.Select(x => x.AdresseIp).Distinct().Count();
        var horsReseau = sessions.Count(x => !postes.EstInterne(x.AdresseIp));
        return new VueTableauDeBordAdmin
        {
            SousTitre = $"Données de l'API Core à {Format.EnAgence(st.GenereLe).ToString("HH\\:mm", CultureInfo.InvariantCulture)} · sécurité sur les 24 dernières heures.",
            Kpis =
            [
                new("EMPLOYÉS ACTIFS", Format.Entier(st.EmployesActifs), "", $"sur {Format.Entier(st.EmployesTotal)} · {Nombre(st.MotsDePasseProvisoires, "mot")} de passe provisoire{(st.MotsDePasseProvisoires > 1 ? "s" : "")}", TendanceKpi.Neutre, Parts.Pourcent(st.EmployesActifs, st.EmployesTotal)),
                new("SESSIONS OUVERTES", Format.Entier(sessions.Count), "",
                    sessions.Count == 0 ? "aucune session" : horsReseau > 0 ? $"{Nombre(horsReseau, "poste")} hors réseau interne" : $"sur {Nombre(postesDistincts, "poste")}",
                    horsReseau > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
                new("CONNEXIONS 24 H", Format.Entier(s.ConnexionsReussies), "", s.ConnexionsEchouees == 0 ? "aucun échec" : Nombre(s.ConnexionsEchouees, "échec"), TendanceKpi.Neutre),
                new("INCIDENTS 24 H", Format.Entier(incidents), "", incidents == 0 ? "rien à signaler" : $"{Nombre(s.AccesInterdits, "accès interdit")} · {Nombre(s.LimitesAtteintes, "limite")}",
                    incidents > 0 ? TendanceKpi.Alerte : TendanceKpi.Neutre),
            ],
            Sessions = sessions.Select(x => Session(x, postes, maintenant, x.EmployeId == courant || x.EmployeId == moi, parEmploye[x.EmployeId])).ToList(),
            Chaleur = sensibles is null ? null : ChaleurVue.Depuis(sensibles, maintenant),
            Transactions = AnneauVue.Depuis(st),
            Effectifs = st.ParRole.Select(EffectifVue.Depuis).ToList(),
            Encours = st.ParDevise.Select(d => new EncoursVue(d.Code, Format.Millions(d.Encours), Nombre(d.Comptes, "compte"))).ToList(),
            Mesures =
            [
                new("Clients actifs", Format.Entier(st.ClientsActifs), Format.Entier(st.ClientsTotal), Parts.Pourcent(st.ClientsActifs, st.ClientsTotal)),
                new("Comptes bloqués", Format.Entier(st.ComptesBloques), Format.Entier(st.ComptesTotal), Parts.Pourcent(st.ComptesBloques, st.ComptesTotal)),
            ],
            SaisiesDuJour = Format.Entier(st.TransactionsSaisiesAujourdhui),
            PartReussies = s.ConnexionsReussies + s.ConnexionsEchouees == 0 ? null : Parts.Pourcent(s.ConnexionsReussies, s.ConnexionsReussies + s.ConnexionsEchouees),
            Securite =
            [
                new("Connexions échouées", Format.Entier(s.ConnexionsEchouees), s.ConnexionsEchouees > 0),
                new("Jetons refusés", Format.Entier(s.JetonsRefuses), s.JetonsRefuses > 0),
                new("Accès interdits", Format.Entier(s.AccesInterdits), s.AccesInterdits > 0),
                new("Limites de débit atteintes", Format.Entier(s.LimitesAtteintes), s.LimitesAtteintes > 0),
                new("Erreurs du serveur", Format.Entier(s.ErreursServeur), s.ErreursServeur > 0),
            ],
            Echecs = echecs.ParLogin.Take(5)
                .Select(e => new EchecVue(Masquage.Texte(e.Login), !e.LoginExistant, Nombre(e.Echecs, "échec"), Format.JourEtHeure(e.Dernier, maintenant))).ToList(),
            EchecsAdresses = echecs.ParAdresse.Take(5)
                .Select(a => new EchecAdresseVue(a.AdresseIp, postes.NomAffiche(a.AdresseIp), postes.NomDe(a.AdresseIp) is null, Nombre(a.Echecs, "échec"),
                    Format.Entier(a.Bloquees), Format.Entier(a.LoginsDistincts), Format.JourEtHeure(a.Dernier, maintenant))).ToList(),
        };
    }

    public static VueTableauDeBordAdmin Erreur(ApiCoreException e, string reference) => new()
    {
        Kpis = LibellesKpi.Select(l => new KpiAdminVue(l, "—", "", "indisponible", TendanceKpi.Vide)).ToList(),
        MessageErreur = MessageErreurApi(e),
        ReferenceIncident = reference,
    };
}
