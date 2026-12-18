namespace StarBank.BackOffice.RH.ApiCore;

/// <summary>
/// Comptes employés du back-office, pour la RH (policy GestionEmployes de l'API Core, rôle RH).
/// L'API Core expose déjà EmployesController (api/employes) : GET liste, GET {id}, POST (création, mot de passe
/// provisoire, DoitChangerMotDePasse = true), POST {id}/desactiver, POST {id}/reactiver, PUT {id}/role,
/// POST {id}/reinitialiser-mot-de-passe. Il lui manque, avant de brancher un client HTTP :
/// - la date d'entrée et la dernière connexion dans EmployeDto ;
/// - le journal du compte (GET api/employes/{id}/journal) ;
/// - un motif dans le corps de desactiver / reactiver (aujourd'hui sans corps : l'audit ne sait pas pourquoi) ;
/// - une clé d'idempotence sur POST api/employes (un double envoi renvoie aujourd'hui « existe déjà ») ;
/// - un code d'erreur distinct pour le doublon de matricule et celui d'identifiant (un seul message aujourd'hui).
/// Seule l'implémentation factice existe (ApiCore:Factices:RH).
/// </summary>
public interface IEmployesApi
{
    /// <summary>Tous les employés (GET api/employes, sans filtre ni pagination : l'effectif tient en une liste).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<Employe>> ListerAsync(CancellationToken ct);

    /// <summary>Fiche d'un employé (GET api/employes/{id}) et son journal (ENDPOINT MANQUANT).</summary>
    /// <returns>null si l'employé n'existe pas.</returns>
    Task<FicheEmploye?> LireAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Crée le compte (POST api/employes) avec un mot de passe provisoire, à changer à la première connexion.
    /// Deux demandes portant la même <see cref="DemandeEmploye.Cle"/> ne créent qu'un seul compte (<see cref="IssueCreationEmploye.DejaCree"/>).
    /// </summary>
    Task<ResultatCreationEmploye> CreerAsync(AuteurRH auteur, DemandeEmploye demande, CancellationToken ct);

    /// <summary>
    /// Désactive (coupe l'accès immédiatement, jetons compris) ou réactive le compte ; motif et auteur au journal.
    /// Règles de l'API Core : personne n'agit sur son propre compte, seul un administrateur agit sur un administrateur,
    /// le dernier administrateur actif ne peut pas être désactivé.
    /// </summary>
    Task<ResultatChangementEmploye> ChangerEtatAsync(AuteurRH auteur, Guid id, DecisionEmploye decision, string motif, CancellationToken ct);
}

/// <summary>Employé qui agit : identifiant de connexion pour le journal et les règles « pas sur soi-même ».</summary>
public sealed record AuteurRH(Guid Id, string Login, bool Administrateur);

/// <param name="Role">Rôle tel que l'API Core l'émet (RolesApi : Guichetier, Conseiller, Comptable, RH, Administrateur).</param>
/// <param name="DerniereConnexion">Absente d'EmployeDto aujourd'hui.</param>
public sealed record Employe(
    Guid Id,
    string Matricule,
    string Nom,
    string Login,
    string Role,
    bool Actif,
    bool DoitChangerMotDePasse,
    DateTimeOffset? DerniereConnexion);

public sealed record EvenementEmploye(DateTimeOffset Quand, string Auteur, string Action, bool Sensible);

/// <param name="EntreLe">Absente d'EmployeDto aujourd'hui.</param>
/// <param name="Journal">Les plus récents d'abord.</param>
public sealed record FicheEmploye(Employe Employe, DateOnly? EntreLe, IReadOnlyList<EvenementEmploye> Journal);

/// <param name="MotDePasseProvisoire">Tiré par le back-office, montré une seule fois à la RH ; jamais journalisé.</param>
public sealed record DemandeEmploye(Guid Cle, string Matricule, string Nom, string Login, string Role, string MotDePasseProvisoire);

public enum IssueCreationEmploye { Cree, DejaCree, Doublon, Refuse }

/// <param name="Champ">Pour un doublon : « Matricule » ou « Login ».</param>
public sealed record ResultatCreationEmploye(IssueCreationEmploye Issue, Guid? Id = null, string? Champ = null, string? Refus = null);

public enum DecisionEmploye { Desactiver, Reactiver }

public enum IssueChangementEmploye { Fait, Introuvable, SansEffet, Refuse }

public sealed record ResultatChangementEmploye(IssueChangementEmploye Issue, string? Refus = null);
