namespace StarBank.BackOffice.RH.ApiCore;

/// <summary>
/// Comptes employés du back-office, pour la RH (policy GestionEmployes de l'API Core, rôle RH).
/// Routes de l'API Core (api/employes) : GET liste, GET {id}, GET {id}/journal, POST (création, en-tête Idempotency-Key),
/// POST {id}/desactiver, {id}/reactiver, {id}/reinitialiser-mot-de-passe, {id}/reinitialiser-second-facteur,
/// {id}/lien-mot-de-passe, PUT {id}/role et {id}/courriel (corps avec motif de 20 à 500 caractères).
/// Implémentation HTTP : <see cref="HttpEmployesApi"/> ; implémentation factice (ApiCore:Factices:RH) : <see cref="FakeEmployesApi"/>.
/// </summary>
public interface IEmployesApi
{
    /// <summary>Tous les employés (GET api/employes, sans filtre ni pagination : l'effectif tient en une liste).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<Employe>> ListerAsync(CancellationToken ct);

    /// <summary>Fiche d'un employé (GET api/employes/{id}) et son journal (GET api/employes/{id}/journal, 50 entrées au plus).</summary>
    /// <returns>null si l'employé n'existe pas.</returns>
    Task<FicheEmploye?> LireAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Crée le compte (POST api/employes) avec un mot de passe provisoire, ou un lien envoyé à l'employé pour choisir le sien.
    /// Deux demandes portant la même <see cref="DemandeEmploye.Cle"/> ne créent qu'un seul compte (<see cref="IssueCreationEmploye.DejaCree"/>).
    /// </summary>
    Task<ResultatCreationEmploye> CreerAsync(AuteurRH auteur, DemandeEmploye demande, CancellationToken ct);

    /// <summary>
    /// Désactive (coupe l'accès immédiatement, jetons compris) ou réactive le compte ; motif et auteur au journal.
    /// Règles de l'API Core : personne n'agit sur son propre compte, seul un administrateur agit sur un administrateur,
    /// le dernier administrateur actif ne peut pas être désactivé.
    /// </summary>
    Task<ResultatChangementEmploye> ChangerEtatAsync(AuteurRH auteur, Guid id, DecisionEmploye decision, string motif, CancellationToken ct);

    /// <summary>
    /// Change le rôle (PUT api/employes/{id}/role) et coupe les sessions ouvertes avec l'ancien. Mêmes règles d'acteur que
    /// <see cref="ChangerEtatAsync"/> ; seul un administrateur attribue les rôles Administrateur et Comptable.
    /// </summary>
    Task<ResultatChangementEmploye> ChangerRoleAsync(AuteurRH auteur, Guid id, string role, string motif, CancellationToken ct);

    /// <summary>
    /// Remplace le mot de passe par un mot de passe provisoire (POST api/employes/{id}/reinitialiser-mot-de-passe) :
    /// l'employé devra en choisir un à sa prochaine connexion. Mêmes règles d'acteur que <see cref="ChangerEtatAsync"/>.
    /// </summary>
    Task<ResultatChangementEmploye> ReinitialiserMotDePasseAsync(AuteurRH auteur, Guid id, string motDePasseProvisoire, string motif, CancellationToken ct);

    /// <summary>
    /// Envoie à l'employé un lien à usage unique pour choisir son mot de passe (POST api/employes/{id}/lien-mot-de-passe).
    /// L'actuel reste valable jusque-là. Ouvert à la RH tant que le compte n'a jamais servi, puis si le second facteur est actif.
    /// </summary>
    Task<ResultatChangementEmploye> EnvoyerLienAsync(AuteurRH auteur, Guid id, string motif, CancellationToken ct);

    /// <summary>Change ou retire (null) l'adresse e-mail (PUT api/employes/{id}/courriel) ; l'ancienne est prévenue. Mêmes droits que <see cref="EnvoyerLienAsync"/>.</summary>
    Task<ResultatChangementEmploye> ModifierCourrielAsync(AuteurRH auteur, Guid id, string? email, string motif, CancellationToken ct);

    /// <summary>
    /// Efface l'enrôlement du second facteur et coupe les sessions (POST api/employes/{id}/reinitialiser-second-facteur) :
    /// l'employé se réenrôlera à sa prochaine connexion. Mêmes règles d'acteur que <see cref="ChangerEtatAsync"/>.
    /// </summary>
    Task<ResultatChangementEmploye> ReinitialiserSecondFacteurAsync(AuteurRH auteur, Guid id, string motif, CancellationToken ct);
}

/// <summary>Employé qui agit : identifiant de connexion pour le journal et les règles « pas sur soi-même ».</summary>
public sealed record AuteurRH(Guid Id, string Login, bool Administrateur);

/// <param name="Role">Rôle tel que l'API Core l'émet (RolesApi : Guichetier, Conseiller, Comptable, RH, Administrateur).</param>
/// <param name="DerniereConnexion">Dernière connexion complète ; null si l'employé ne s'est jamais connecté.</param>
/// <param name="SecondFacteur">État du second facteur (code à 6 chiffres) du compte.</param>
/// <param name="Email">Adresse professionnelle, pour les liens de mot de passe ; facultative.</param>
/// <param name="DerniereAdresseIp">Adresse du poste de la dernière connexion, vue par l'API Core ; facultative (absente avant la première connexion).</param>
public sealed record Employe(
    Guid Id,
    string Matricule,
    string Nom,
    string Login,
    string Role,
    bool Actif,
    bool DoitChangerMotDePasse,
    DateTimeOffset? DerniereConnexion,
    EtatSecondFacteur SecondFacteur = EtatSecondFacteur.AEnroler,
    string? DerniereAdresseIp = null,
    string? Email = null);

/// <summary>AEnroler : pas encore d'application d'authentification liée (ou réinitialisé). Bloque : trop de codes faux, il faut réinitialiser.</summary>
public enum EtatSecondFacteur { AEnroler, Actif, Bloque }

/// <param name="Motif">Motif saisi par l'auteur pour une action sensible.</param>
public sealed record EvenementEmploye(DateTimeOffset Quand, string Auteur, string Action, bool Sensible, string? Motif = null);

/// <param name="EntreLe">Jour de création du compte, en heure d'agence.</param>
/// <param name="Journal">Les plus récents d'abord.</param>
public sealed record FicheEmploye(Employe Employe, DateOnly? EntreLe, IReadOnlyList<EvenementEmploye> Journal);

/// <param name="MotDePasseProvisoire">Tiré par le back-office, montré une seule fois à la RH, jamais journalisé ; null : un lien part à <paramref name="Email"/>.</param>
public sealed record DemandeEmploye(Guid Cle, string Matricule, string Nom, string Login, string Role, string? MotDePasseProvisoire, string? Email = null);

public enum IssueCreationEmploye { Cree, DejaCree, Doublon, Refuse }

/// <param name="Champ">Pour un doublon : « Matricule » ou « Login ».</param>
public sealed record ResultatCreationEmploye(IssueCreationEmploye Issue, Guid? Id = null, string? Champ = null, string? Refus = null);

public enum DecisionEmploye { Desactiver, Reactiver }

public enum IssueChangementEmploye { Fait, Introuvable, SansEffet, Refuse }

public sealed record ResultatChangementEmploye(IssueChangementEmploye Issue, string? Refus = null);
