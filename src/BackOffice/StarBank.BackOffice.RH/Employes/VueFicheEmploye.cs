using System.Globalization;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;

namespace StarBank.BackOffice.RH.Employes;

public sealed record InfoVue(string Terme, string Valeur, bool Mono = false);

public sealed record EvenementVue(string Action, string Meta, bool Sensible, string? Motif = null);

/// <summary>Action sensible proposée sur la fiche (fenêtre avec motif, case de confirmation, POST puis redirection).</summary>
public enum ActionCompte { Desactiver, Reactiver, ChangerRole, ModifierCourriel, ReinitialiserMotDePasse, ReinitialiserSecondFacteur }

/// <summary>Textes de la fenêtre d'une action : la page ne compose rien.</summary>
public sealed record TexteAction(string Titre, string Explication, string Exemple, string Confirmation, string Bouton, bool Danger);

/// <summary>Fiche employé, déjà mise en forme : la vue ne calcule rien.</summary>
public sealed class VueFicheEmploye
{
    public const int MotifMin = 20;
    public const int MotifMax = 500;
    public const int EvenementsAffiches = 6;

    public required Guid Id { get; init; }
    public required string Nom { get; init; }
    public required string Matricule { get; init; }
    public required string SousTitre { get; init; }
    public bool Administrateur { get; init; }
    public required (string Libelle, StatutPastille Statut) Statut { get; init; }
    public required (string Libelle, StatutPastille Statut) SecondFacteur { get; init; }
    public required string ExplicationSecondFacteur { get; init; }
    public required bool Provisoire { get; init; }
    public required bool Actif { get; init; }
    public required IReadOnlyList<InfoVue> Informations { get; init; }
    public required IReadOnlyList<EvenementVue> Journal { get; init; }

    /// <summary>Raison pour laquelle l'employé connecté ne peut pas agir sur ce compte ; null s'il le peut.</summary>
    public required string? Interdit { get; init; }

    /// <summary>L'employé connecté est administrateur (seul à pouvoir réinitialiser un second facteur).</summary>
    public required bool AuteurAdministrateur { get; init; }

    public required EtatSecondFacteur EtatSecondFacteur { get; init; }

    public required string Role { get; init; }
    public required string? Email { get; init; }
    public required bool JamaisConnecte { get; init; }

    /// <summary>Rôles que l'employé connecté peut donner à la place du rôle actuel.</summary>
    public IReadOnlyList<RoleVue> AutresRoles => VueNouvelEmploye.AutresRoles(Role, AuteurAdministrateur);

    public string Url => LiensRH.FicheEmploye(Id);
    public bool PeutDesactiver => Interdit is null && Actif;
    public bool PeutReactiver => Interdit is null && !Actif;

    public bool PeutChangerRole => Interdit is null && Actif;

    /// <summary>Les réinitialisations n'ont de sens que sur un compte actif (un compte désactivé ne se connecte pas).</summary>
    public bool PeutReinitialiser => Interdit is null && Actif;

    /// <summary>
    /// Mot de passe provisoire : hors administrateur, seulement si le second facteur est actif : sur un compte à enrôler, qui connaît le nouveau mot de passe
    /// pourrait lier sa propre application à la place de l'employé (règle de l'API Core).
    /// </summary>
    public bool PeutDonnerProvisoire => PeutReinitialiser && (AuteurAdministrateur || EtatSecondFacteur == EtatSecondFacteur.Actif);

    /// <summary>L'adresse et le lien restent ouverts à la RH tant que le compte n'a jamais servi (règle de l'API Core).</summary>
    public bool PeutModifierCourriel => PeutReinitialiser && (JamaisConnecte || PeutDonnerProvisoire);
    public bool PeutEnvoyerLien => PeutModifierCourriel && Email is not null;
    public bool PeutReinitialiserMotDePasse => PeutDonnerProvisoire || PeutEnvoyerLien;

    public IReadOnlyList<ModeVue> Modes(string? choisi) => ModesMotDePasse.Cartes(choisi, PeutEnvoyerLien, PeutDonnerProvisoire);

    /// <summary>Réservé à l'administrateur (règle de l'API Core) : la RH ne peut pas délier l'application d'un employé.</summary>
    public bool PeutReinitialiserSecondFacteur => PeutReinitialiser && AuteurAdministrateur;

    /// <summary>Pourquoi une réinitialisation n'est pas proposée à l'employé connecté ; null si les deux le sont.</summary>
    public string? AideReinitialisation => !PeutReinitialiser || AuteurAdministrateur ? null
        : PeutDonnerProvisoire
            ? "La réinitialisation du second facteur est réservée à un administrateur."
            : PeutEnvoyerLien ? "Compte jamais utilisé : envoyez un nouveau lien si le premier a expiré. Le reste est réservé à un administrateur."
            : "Second facteur non enrôlé : la réinitialisation du mot de passe et du second facteur est réservée à un administrateur.";

    public bool Autorise(ActionCompte a) => a switch
    {
        ActionCompte.Desactiver => PeutDesactiver,
        ActionCompte.Reactiver => PeutReactiver,
        ActionCompte.ChangerRole => PeutChangerRole,
        ActionCompte.ModifierCourriel => PeutModifierCourriel,
        ActionCompte.ReinitialiserMotDePasse => PeutReinitialiserMotDePasse,
        _ => PeutReinitialiserSecondFacteur
    };

    public string Adresse(ActionCompte a) => $"{Url}?decision={Code(a)}";

    public static string Code(ActionCompte a) => a switch
    {
        ActionCompte.Desactiver => "desactiver",
        ActionCompte.Reactiver => "reactiver",
        ActionCompte.ChangerRole => "role",
        ActionCompte.ModifierCourriel => "courriel",
        ActionCompte.ReinitialiserMotDePasse => "mot-de-passe",
        _ => "second-facteur"
    };

    public static ActionCompte? LireAction(string? code) => code switch
    {
        "desactiver" => ActionCompte.Desactiver,
        "reactiver" => ActionCompte.Reactiver,
        "role" => ActionCompte.ChangerRole,
        "courriel" => ActionCompte.ModifierCourriel,
        "mot-de-passe" => ActionCompte.ReinitialiserMotDePasse,
        "second-facteur" => ActionCompte.ReinitialiserSecondFacteur,
        _ => null
    };

    public TexteAction Texte(ActionCompte a) => a switch
    {
        ActionCompte.Desactiver => new("Désactiver le compte",
            "L'employé ne pourra plus se connecter ; ses sessions et jetons en cours sont coupés immédiatement.",
            "Ex. fin de contrat au 31/12, demande de la direction d'agence",
            $"Je confirme la désactivation du compte de {Nom}", "Désactiver le compte", true),
        ActionCompte.Reactiver => new("Réactiver le compte",
            "L'employé pourra de nouveau se connecter avec son rôle actuel.",
            "Ex. retour de congé, accès validé par la direction d'agence",
            $"Je confirme la réactivation du compte de {Nom}", "Réactiver le compte", false),
        ActionCompte.ChangerRole => new("Changer le rôle",
            "L'employé garde son matricule et son identifiant. Ses sessions en cours sont coupées : il se reconnecte avec les écrans de son nouveau rôle."
                + Role switch
                {
                    RolesApi.Guichetier => " Vérifiez d'abord que sa caisse est clôturée.",
                    RolesApi.Conseiller => " Les clients qu'il suit restent à son nom.",
                    _ => ""
                },
            "Ex. mutation au service clientèle, décision de la direction d'agence",
            $"Je confirme le changement de rôle de {Nom}", "Changer le rôle", false),
        ActionCompte.ModifierCourriel => new("Modifier l'adresse e-mail",
            Email is null ? "Cette adresse recevra les liens pour choisir un mot de passe."
                : $"Adresse actuelle : {Email}. Elle sera prévenue du changement, et un lien déjà envoyé ne fonctionnera plus.",
            "Ex. faute de frappe à la création, vérifiée avec l'employé",
            $"Je confirme la nouvelle adresse e-mail de {Nom}", "Enregistrer l'adresse", false),
        ActionCompte.ReinitialiserMotDePasse => new("Réinitialiser le mot de passe",
            Email is null
                ? "Pour envoyer plutôt un lien, ajoutez d'abord l'adresse e-mail de l'employé."
                : $"Avec le lien, envoyé à {Email}, l'ancien mot de passe marche jusqu'à ce que l'employé en choisisse un. Avec un mot de passe provisoire, il cesse de marcher aussitôt.",
            "Ex. mot de passe oublié, identité vérifiée au guichet RH",
            $"Je confirme la réinitialisation du mot de passe de {Nom}", "Réinitialiser le mot de passe", true),
        _ => new("Réinitialiser le second facteur",
            "L'application d'authentification liée au compte est déliée et les sessions en cours sont coupées. L'employé se réenrôlera à sa prochaine connexion.",
            "Ex. téléphone perdu, identité vérifiée au guichet RH",
            $"Je confirme la réinitialisation du second facteur de {Nom}", "Réinitialiser le second facteur", true)
    };

    private static string Date(DateOnly d) => d.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);

    public static VueFicheEmploye Depuis(FicheEmploye f, AuteurRH auteur, DateTimeOffset maintenant, ConfigurationPostes postes)
    {
        var e = f.Employe;
        string? interdit = null;
        if (string.Equals(e.Login, auteur.Login, StringComparison.OrdinalIgnoreCase))
            interdit = "C'est votre propre compte : un autre employé de la RH doit agir dessus.";
        else if (e.Role == RolesApi.Administrateur && !auteur.Administrateur)
            interdit = "Compte administrateur : seul un administrateur peut agir dessus.";

        var (libelle2f, pastille2f, explication2f) = e.SecondFacteur switch
        {
            EtatSecondFacteur.Actif => ("Actif", StatutPastille.Ok, "Un code à 6 chiffres est demandé à chaque connexion."),
            EtatSecondFacteur.Bloque => ("Bloqué", StatutPastille.Erreur, "Trop de codes faux : l'employé est bloqué. Un administrateur doit réinitialiser son second facteur pour qu'il se réenrôle."),
            _ => ("À enrôler", StatutPastille.Attente, "L'employé liera son application d'authentification à sa prochaine connexion.")
        };

        return new VueFicheEmploye
        {
            Id = e.Id,
            Nom = e.Nom,
            Matricule = e.Matricule,
            SousTitre = RolesApi.Libelle(e.Role) + (f.EntreLe is { } entre ? $" · depuis {Format.Mois[entre.Month - 1]} {entre.Year}" : ""),
            Administrateur = e.Role == RolesApi.Administrateur,
            Statut = VueEmployes.Statut(e),
            SecondFacteur = (libelle2f, pastille2f),
            ExplicationSecondFacteur = explication2f,
            Provisoire = e.Actif && e.DoitChangerMotDePasse,
            Actif = e.Actif,
            Informations =
            [
                new("Matricule", e.Matricule, true),
                new("Identifiant de connexion", e.Login, true),
                new("E-mail", e.Email ?? "—"),
                new("Rôle", RolesApi.Libelle(e.Role)),
                new("Entré le", f.EntreLe is { } d ? Date(d) : "—"),
                new("Dernière connexion", e.DerniereConnexion is { } c ? Format.JourEtHeure(c, maintenant) : "jamais"),
                .. e.DerniereAdresseIp is { } ip
                    ? new[] { new InfoVue("Dernier poste", postes.NomAffiche(ip) + " · " + ip) }
                    : Array.Empty<InfoVue>(),
                new("Mot de passe", e.DoitChangerMotDePasse ? "pas encore choisi par l'employé" : "choisi par l'employé"),
                new("Second facteur", libelle2f.ToLowerInvariant()),
            ],
            Journal = f.Journal.Take(EvenementsAffiches)
                .Select(j => new EvenementVue(j.Action, $"{Format.JourEtHeure(j.Quand, maintenant)} · {j.Auteur}", j.Sensible, j.Motif)).ToList(),
            Interdit = interdit,
            AuteurAdministrateur = auteur.Administrateur,
            EtatSecondFacteur = e.SecondFacteur,
            Role = e.Role,
            Email = e.Email,
            JamaisConnecte = e.DerniereConnexion is null,
        };
    }

    public const string ToastLien = "Lien envoyé dans quelques secondes · valable 15 minutes, motif enregistré dans le journal d'audit";

    public static string Toast(ActionCompte a, IssueChangementEmploye issue) => issue == IssueChangementEmploye.SansEffet
        ? "Aucun changement : le compte avait déjà été modifié."
        : a switch
        {
            ActionCompte.Desactiver => "Compte désactivé · sessions coupées, motif enregistré dans le journal d'audit",
            ActionCompte.Reactiver => "Compte réactivé · motif enregistré dans le journal d'audit",
            ActionCompte.ChangerRole => "Rôle changé · sessions coupées, motif enregistré dans le journal d'audit",
            ActionCompte.ModifierCourriel => "Adresse e-mail enregistrée · motif enregistré dans le journal d'audit",
            ActionCompte.ReinitialiserMotDePasse => "Mot de passe réinitialisé · motif enregistré dans le journal d'audit",
            _ => "Second facteur réinitialisé · sessions coupées, l'employé se réenrôlera à sa prochaine connexion"
        };
}
