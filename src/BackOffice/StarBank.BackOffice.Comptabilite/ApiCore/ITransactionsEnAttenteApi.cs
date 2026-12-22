namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Validation des opérations par la comptabilité (principe des quatre yeux), historique et état du jour.
/// L'API Core expose GET api/transactions/en-attente, GET api/transactions/decisions (période, statut, recherche, pagination),
/// GET api/transactions/{id}/decision et POST api/transactions/{id}/valider|rejeter (motif) : voir <c>HttpTransactionsEnAttenteApi</c>.
/// Il n'y a pas de route « état du jour » : le client la compose avec les décisions du jour et GET api/transactions/executees
/// (espèces du guichet exécutées sans validation). La version factice sert à la démonstration.
/// </summary>
public interface ITransactionsEnAttenteApi
{
    /// <summary>Les plus anciennes d'abord.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<TransactionEnAttente>> ListerAsync(Validateur comptable, CancellationToken ct);

    /// <exception cref="Commun.ApiCore.ApiCoreException">
    /// L'API Core ne répond pas, renvoie une erreur, ou refuse la décision pour une règle de gestion (solde insuffisant,
    /// compte bloqué… : <see cref="Commun.ApiCore.ApiCoreException.EstRefusMetier"/>, message dans Probleme.Detail).
    /// L'opération reste alors en attente.
    /// </exception>
    Task<IssueDecision> DeciderAsync(Validateur comptable, Guid transactionId, DecisionTransaction decision, string motif, CancellationToken ct);

    /// <summary>
    /// Historique des décisions, les plus récentes d'abord (GET api/transactions/decisions). Le résumé porte sur la période seule,
    /// sans le filtre ni la recherche.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<PageHistorique> ListerHistoriqueAsync(Validateur comptable, RechercheHistorique recherche, CancellationToken ct);

    /// <summary>Null si la transaction n'a pas encore de décision ou n'existe pas.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<DecisionPassee?> LireDecisionAsync(Validateur comptable, Guid transactionId, CancellationToken ct);

    /// <summary>
    /// Les décisions d'une journée (heure de l'agence), dans l'ordre chronologique, et pour aujourd'hui ce qui reste à valider
    /// (composé à partir de api/transactions/decisions et api/transactions/en-attente).
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<EtatDuJour> LireEtatDuJourAsync(Validateur comptable, DateOnly jour, CancellationToken ct);
}

/// <param name="EnAttente">Transactions encore en attente : seulement pour aujourd'hui (null pour un jour passé).</param>
/// <param name="Especes">Espèces du guichet exécutées sans validation ce jour-là (null si la lecture n'est pas disponible).</param>
public sealed record EtatDuJour(
    DateOnly Jour,
    IReadOnlyList<DecisionPassee> Decisions,
    IReadOnlyList<TransactionEnAttente>? EnAttente,
    EspecesGuichet? Especes = null);

/// <summary>Dépôts et retraits d'espèces exécutés au guichet sous le seuil de validation, avec les totaux de la période.</summary>
public sealed record EspecesGuichet(int Depots, decimal MontantDepots, int Retraits, decimal MontantRetraits, IReadOnlyList<OperationExecutee> Operations);

/// <param name="Client">Nom complet ou raison sociale.</param>
/// <param name="Operation">« Dépôt » ou « Retrait ».</param>
public sealed record OperationExecutee(
    string Reference,
    string Compte,
    string Client,
    string Operation,
    decimal Montant,
    string SaisiePar,
    DateTimeOffset SaisieLe);

public enum PeriodeHistorique { Aujourdhui, SeptJours, TrenteJours }

public enum FiltreDecisions { Toutes, Validees, Rejetees }

/// <param name="Texte">Référence, client, compte ou employé (sans tenir compte de la casse ni des accents).</param>
public sealed record RechercheHistorique(PeriodeHistorique Periode, FiltreDecisions Filtre, string? Texte, int Page, int Taille);

public sealed record DecisionPassee(
    Guid Id,
    string Reference,
    string Compte,
    string Client,
    string Operation,
    decimal Montant,
    string SaisiePar,
    DateTimeOffset SaisieLe,
    DecisionTransaction Decision,
    string DecidePar,
    DateTimeOffset DecideLe,
    string Motif);

public sealed record ResumeHistorique(int Decisions, int Validees, int Rejetees, decimal MontantValide);

public sealed record PageHistorique(IReadOnlyList<DecisionPassee> Decisions, int Total, int Page, int Taille, ResumeHistorique Resume);

/// <summary>Employé qui décide : identifiant pour les droits, identifiant de connexion pour le journal.</summary>
public sealed record Validateur(Guid Id, string Login);

public enum DecisionTransaction { Valider, Rejeter }

public enum IssueDecision
{
    Faite,
    Introuvable,
    /// <summary>Un autre comptable l'a déjà traitée.</summary>
    DejaTraitee,
    /// <summary>Celui qui a saisi l'opération ne peut pas la valider ni la rejeter.</summary>
    QuatreYeux,
}

/// <param name="Client">Nom complet ou raison sociale (peut être long).</param>
/// <param name="SaisiePar">Identifiant de connexion de l'employé qui a saisi l'opération.</param>
/// <param name="CompteDestination">Compte bénéficiaire d'un virement ; null pour un dépôt ou un retrait.</param>
/// <param name="ClientDestination">Titulaire du compte bénéficiaire d'un virement ; null sinon.</param>
/// <param name="Libelle">Libellé saisi ; au guichet, il dit si c'est le cumul du jour qui a dépassé le seuil.</param>
/// <param name="MotifSaisie">Motif donné à la saisie ; null sinon.</param>
public sealed record TransactionEnAttente(
    Guid Id,
    string Reference,
    string Compte,
    string Client,
    string Operation,
    decimal Montant,
    string SaisiePar,
    DateTimeOffset SaisieLe,
    string? CompteDestination = null,
    string? ClientDestination = null,
    string? Libelle = null,
    string? MotifSaisie = null);
