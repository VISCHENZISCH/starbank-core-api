using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.RH.ApiCore;

/// <summary>
/// Effectif de démonstration : les six comptes de connexion de FakeAuthApi, puis seize employés de l'agence
/// (deux désactivés, un mot de passe provisoire, un second facteur bloqué). Les créations, changements d'état,
/// réinitialisations et le journal sont gardés en mémoire tant que l'application tourne. Mêmes règles que l'API Core :
/// motif de 20 à 500 caractères, pas d'action sur son propre compte, administrateur protégé, clé d'idempotence. ApiCore:Demo:EtatClients = « erreur » simule une panne de l'API.
/// </summary>
public sealed class FakeEmployesApi(IOptions<DemoOptions> demo, TimeProvider horloge) : IEmployesApi
{
    public static Guid IdDe(int n) => Guid.Parse($"6f1c2a4e-0000-4000-8000-{n:D12}");

    /// <summary>Employés de l'agence en plus des comptes de connexion : (n°, matricule, nom, identifiant, rôle, actif, provisoire, jours sans connexion).</summary>
    private static readonly (int N, string Matricule, string Nom, string Login, string Role, bool Actif, bool Provisoire, int? Jours)[] Agence =
    [
        (1001, "CNS-003", "R. Agossou", "conseiller.03", RolesApi.Conseiller, true, false, 0),
        (1002, "CNS-004", "E. Mensah", "conseiller.04", RolesApi.Conseiller, true, false, 1),
        (1003, "CNS-005", "G. Zannou", "conseiller.05", RolesApi.Conseiller, false, false, 64),
        (1004, "CNS-006", "P. Lokossou", "conseiller.06", RolesApi.Conseiller, true, false, 2),
        (1005, "GCH-002", "C. Houngbo", "guichet.02", RolesApi.Guichetier, true, false, 0),
        (1006, "GCH-003", "N. Assogba", "guichet.03", RolesApi.Guichetier, true, false, 0),
        (1007, "GCH-004", "Y. Kiki", "guichet.04", RolesApi.Guichetier, true, true, null),
        (1008, "GCH-005", "O. Djossou", "guichet.05", RolesApi.Guichetier, false, false, 120),
        (1009, "GCH-006", "T. Gbaguidi", "guichet.06", RolesApi.Guichetier, true, false, 3),
        (1010, "CPT-002", "L. Quenum", "compta.02", RolesApi.Comptable, true, false, 1),
        (1011, "CPT-003", "M. Tchibozo", "compta.03", RolesApi.Comptable, true, false, 5),
        (1012, "RH-002", "H. Padonou", "rh.02", RolesApi.RH, true, false, 9),
        (1013, "CNS-007", "V. Amoussou", "conseiller.07", RolesApi.Conseiller, true, false, 0),
        (1014, "CNS-008", "J. Sossou", "conseiller.08", RolesApi.Conseiller, true, false, 4),
        (1015, "GCH-007", "I. Yessoufou", "guichet.07", RolesApi.Guichetier, true, false, 1),
        (1016, "ADM-002", "K. Glèlè", "admin.02", RolesApi.Administrateur, true, false, 14),
    ];

    private sealed class Etat
    {
        public required Employe Employe { get; set; }
        public DateOnly? EntreLe { get; init; }
        public List<EvenementEmploye> Journal { get; } = [];
    }

    private readonly Lazy<List<Etat>> _employes = new(() => Initialiser(horloge.GetUtcNow()));

    /// <summary>Clé d'idempotence → employé créé.</summary>
    private readonly Dictionary<Guid, Guid> _creations = [];

    /// <summary>Adresse du poste de la dernière connexion : le réseau interne de l'agence (10.10.30.x), sauf un poste inconnu (1011).</summary>
    private static string AdresseDe(int n) => $"10.10.30.{20 + n % 40}";

    private static List<Etat> Initialiser(DateTimeOffset maintenant)
    {
        var jour = Format.EnAgence(maintenant);
        DateTimeOffset Il_y_a(int jours, int n) =>
            new DateTimeOffset(jour.Year, jour.Month, jour.Day, 8 + n % 9, (n * 7) % 60, 0, jour.Offset).AddDays(-jours);
        var aujourdhui = DateOnly.FromDateTime(jour.DateTime);

        var liste = FakeAuthApi.Employes.Select((e, i) => new Etat
        {
            Employe = new Employe(e.Id, e.Matricule, e.Nom, e.Login, e.Role, e.Actif, e.DoitChangerMotDePasse,
                e.DoitChangerMotDePasse ? null : Il_y_a(i % 2, i),
                e.DoitChangerMotDePasse ? EtatSecondFacteur.AEnroler : EtatSecondFacteur.Actif,
                e.DoitChangerMotDePasse ? null : AdresseDe(i), $"{e.Login}@starbank.example"),
            EntreLe = aujourdhui.AddDays(-(400 + i * 170)),
        }).ToList();
        liste.AddRange(Agence.Select(a => new Etat
        {
            Employe = new Employe(IdDe(a.N), a.Matricule, a.Nom, a.Login, a.Role, a.Actif, a.Provisoire,
                a.Jours is { } j ? Il_y_a(j, a.N) : null,
                a.N == 1011 ? EtatSecondFacteur.Bloque : a.Jours is null ? EtatSecondFacteur.AEnroler : EtatSecondFacteur.Actif,
                a.Jours is null ? null : a.N == 1011 ? "192.168.1.77" : AdresseDe(a.N),
                a.N == 1006 ? null : $"{a.Login}@starbank.example"),
            EntreLe = aujourdhui.AddDays(-(a.Provisoire ? 2 : 200 + a.N % 37 * 31)),
        }));
        foreach (var e in liste)
        {
            var creation = new DateTimeOffset(e.EntreLe!.Value.ToDateTime(new TimeOnly(9, 0)), Format.HeureAgence);
            e.Journal.Add(new(creation, "rh.01", "Création du compte", false));
            if (!e.Employe.Actif)
                e.Journal.Add(new(creation.AddDays(150), "rh.01", "Désactivation du compte", true));
        }
        return liste;
    }

    private void SimulerPanne()
    {
        if (string.Equals(demo.Value.EtatClients?.Trim(), "erreur", StringComparison.OrdinalIgnoreCase))
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
    }

    public Task<IReadOnlyList<Employe>> ListerAsync(CancellationToken ct)
    {
        SimulerPanne();
        lock (_employes) return Task.FromResult<IReadOnlyList<Employe>>(
            _employes.Value.Select(e => e.Employe).OrderBy(e => e.Matricule, StringComparer.Ordinal).ToList());
    }

    public Task<FicheEmploye?> LireAsync(Guid id, CancellationToken ct)
    {
        SimulerPanne();
        lock (_employes)
        {
            var e = _employes.Value.FirstOrDefault(x => x.Employe.Id == id);
            return Task.FromResult(e is null ? null : new FicheEmploye(e.Employe, e.EntreLe, e.Journal.OrderByDescending(j => j.Quand).ToList()));
        }
    }

    public Task<ResultatCreationEmploye> CreerAsync(AuteurRH auteur, DemandeEmploye d, CancellationToken ct)
    {
        SimulerPanne();
        lock (_employes)
        {
            if (_creations.TryGetValue(d.Cle, out var deja))
                return Task.FromResult(new ResultatCreationEmploye(IssueCreationEmploye.DejaCree, deja));
            if (d.Role == RolesApi.Administrateur && !auteur.Administrateur)
                return Task.FromResult(new ResultatCreationEmploye(IssueCreationEmploye.Refuse, Refus: "Seul un administrateur peut attribuer le rôle Administrateur."));
            if (d.Role == RolesApi.Comptable && !auteur.Administrateur)
                return Task.FromResult(new ResultatCreationEmploye(IssueCreationEmploye.Refuse, Refus: "Seul un administrateur peut attribuer le rôle Comptable."));
            if (d.MotDePasseProvisoire is null ? d.Email is null : d.MotDePasseProvisoire.Length < 12)
                return Task.FromResult(new ResultatCreationEmploye(IssueCreationEmploye.Refuse, Refus: "Indiquez une adresse e-mail, ou un mot de passe provisoire d'au moins 12 caractères."));

            var liste = _employes.Value;
            if (liste.Any(e => string.Equals(e.Employe.Matricule, d.Matricule, StringComparison.OrdinalIgnoreCase)))
                return Task.FromResult(new ResultatCreationEmploye(IssueCreationEmploye.Doublon, Champ: nameof(DemandeEmploye.Matricule)));
            if (liste.Any(e => string.Equals(e.Employe.Login, d.Login, StringComparison.OrdinalIgnoreCase)))
                return Task.FromResult(new ResultatCreationEmploye(IssueCreationEmploye.Doublon, Champ: nameof(DemandeEmploye.Login)));

            var maintenant = horloge.GetUtcNow();
            var id = Guid.NewGuid();
            var etat = new Etat
            {
                Employe = new Employe(id, d.Matricule, d.Nom, d.Login, d.Role, true, true, null, EtatSecondFacteur.AEnroler, Email: d.Email),
                EntreLe = DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime),
            };
            etat.Journal.Add(new(maintenant, auteur.Login, "Création du compte", false));
            liste.Add(etat);
            _creations[d.Cle] = id;
            return Task.FromResult(new ResultatCreationEmploye(IssueCreationEmploye.Cree, id));
        }
    }

    public Task<ResultatChangementEmploye> ChangerEtatAsync(AuteurRH auteur, Guid id, DecisionEmploye decision, string motif, CancellationToken ct)
    {
        var desactiver = decision == DecisionEmploye.Desactiver;
        return Agir(auteur, id, motif, desactiver ? "désactiver" : "réactiver", (liste, cible) =>
        {
            var actif = !desactiver;
            if (cible.Employe.Actif == actif) return new ResultatChangementEmploye(IssueChangementEmploye.SansEffet);
            if (desactiver && cible.Employe.Role == RolesApi.Administrateur
                && !liste.Any(e => e != cible && e.Employe.Role == RolesApi.Administrateur && e.Employe.Actif))
                return Refus("Opération impossible : c'est le dernier administrateur actif.");

            cible.Employe = cible.Employe with { Actif = actif };
            Tracer(cible, auteur, actif ? "Réactivation du compte" : "Désactivation du compte · sessions coupées", !actif, motif);
            return Fait;
        });
    }

    public Task<ResultatChangementEmploye> ChangerRoleAsync(AuteurRH auteur, Guid id, string role, string motif, CancellationToken ct) =>
        Agir(auteur, id, motif, "changer le rôle de", (liste, cible) =>
        {
            if (cible.Employe.Role == role) return new ResultatChangementEmploye(IssueChangementEmploye.SansEffet);
            if (role is RolesApi.Administrateur or RolesApi.Comptable && !auteur.Administrateur)
                return Refus($"Seul un administrateur peut attribuer le rôle {role}.");
            if (cible.Employe is { Role: RolesApi.Administrateur, Actif: true }
                && !liste.Any(e => e != cible && e.Employe.Role == RolesApi.Administrateur && e.Employe.Actif))
                return Refus("Opération impossible : c'est le dernier administrateur actif.");
            cible.Employe = cible.Employe with { Role = role };
            Tracer(cible, auteur, "Changement de rôle", true, motif);
            return Fait;
        });

    public Task<ResultatChangementEmploye> ReinitialiserMotDePasseAsync(AuteurRH auteur, Guid id, string motDePasseProvisoire, string motif, CancellationToken ct) =>
        Agir(auteur, id, motif, "réinitialiser le mot de passe de", (_, cible) =>
        {
            if (!auteur.Administrateur && cible.Employe.SecondFacteur != EtatSecondFacteur.Actif)
                return Refus("Second facteur non enrôlé : seul un administrateur peut réinitialiser le mot de passe de ce compte.");
            if (motDePasseProvisoire.Length < 12)
                return Refus("Le mot de passe provisoire doit faire au moins 12 caractères.");
            cible.Employe = cible.Employe with { DoitChangerMotDePasse = true };
            Tracer(cible, auteur, "Réinitialisation du mot de passe · mot de passe provisoire", true, motif);
            return Fait;
        });

    public Task<ResultatChangementEmploye> EnvoyerLienAsync(AuteurRH auteur, Guid id, string motif, CancellationToken ct) =>
        Agir(auteur, id, motif, "envoyer un lien de mot de passe à", (_, cible) =>
        {
            if (!PeutEcrire(auteur, cible)) return Refus("Second facteur non enrôlé : seul un administrateur peut envoyer un lien de mot de passe à ce compte.");
            if (!cible.Employe.Actif) return Refus("Ce compte est désactivé : réactivez-le avant d'envoyer un lien.");
            if (cible.Employe.Email is null) return Refus("Cet employé n'a pas d'adresse e-mail.");
            Tracer(cible, auteur, "Envoi d'un lien de mot de passe", true, motif);
            return Fait;
        });

    public Task<ResultatChangementEmploye> ModifierCourrielAsync(AuteurRH auteur, Guid id, string? email, string motif, CancellationToken ct) =>
        Agir(auteur, id, motif, "modifier l'adresse e-mail de", (_, cible) =>
        {
            if (!PeutEcrire(auteur, cible)) return Refus("Second facteur non enrôlé : seul un administrateur peut modifier l'adresse e-mail de ce compte.");
            if (string.Equals(cible.Employe.Email, email, StringComparison.OrdinalIgnoreCase)) return Refus("L'adresse e-mail est identique : rien à modifier.");
            cible.Employe = cible.Employe with { Email = email };
            Tracer(cible, auteur, "Modification de l'adresse e-mail", true, motif);
            return Fait;
        });

    private static bool PeutEcrire(AuteurRH auteur, Etat cible) =>
        auteur.Administrateur || cible.Employe.DerniereConnexion is null || cible.Employe.SecondFacteur == EtatSecondFacteur.Actif;

    public Task<ResultatChangementEmploye> ReinitialiserSecondFacteurAsync(AuteurRH auteur, Guid id, string motif, CancellationToken ct) =>
        Agir(auteur, id, motif, "réinitialiser le second facteur de", (_, cible) =>
        {
            if (!auteur.Administrateur)
                return Refus("Seul un administrateur peut réinitialiser le second facteur d'un employé.");
            cible.Employe = cible.Employe with { SecondFacteur = EtatSecondFacteur.AEnroler };
            Tracer(cible, auteur, "Réinitialisation du second facteur · sessions coupées", true, motif);
            return Fait;
        });

    private static readonly ResultatChangementEmploye Fait = new(IssueChangementEmploye.Fait);

    private static ResultatChangementEmploye Refus(string raison) => new(IssueChangementEmploye.Refuse, raison);

    private void Tracer(Etat cible, AuteurRH auteur, string action, bool sensible, string motif) =>
        cible.Journal.Add(new(horloge.GetUtcNow(), auteur.Login, action, sensible, motif.Trim()));

    /// <summary>Règles communes aux actions sur un compte : motif, employé connu, pas soi-même, administrateur protégé.</summary>
    private Task<ResultatChangementEmploye> Agir(AuteurRH auteur, Guid id, string motif, string verbe,
        Func<List<Etat>, Etat, ResultatChangementEmploye> action)
    {
        SimulerPanne();
        lock (_employes)
        {
            var liste = _employes.Value;
            var cible = liste.FirstOrDefault(e => e.Employe.Id == id);
            if (cible is null) return Task.FromResult(new ResultatChangementEmploye(IssueChangementEmploye.Introuvable));
            var longueur = motif?.Trim().Length ?? 0;
            if (longueur is < 20 or > 500) return Task.FromResult(Refus("Le motif doit faire entre 20 et 500 caractères."));
            if (string.Equals(cible.Employe.Login, auteur.Login, StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(Refus($"Vous ne pouvez pas {verbe} votre propre compte."));
            if (cible.Employe.Role == RolesApi.Administrateur && !auteur.Administrateur)
                return Task.FromResult(Refus("Seul un administrateur peut agir sur le compte d'un administrateur."));
            return Task.FromResult(action(liste, cible));
        }
    }
}
