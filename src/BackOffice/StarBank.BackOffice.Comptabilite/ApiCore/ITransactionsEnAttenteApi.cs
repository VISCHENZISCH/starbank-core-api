namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Validation des opérations par la comptabilité (principe des quatre yeux).
/// L'API Core expose POST /api/transactions/{id}/valider et /rejeter (motif), mais il lui manque :
/// la liste des transactions en attente (GET /api/transactions?statut=EnAttente, avec client, compte et auteur),
/// et le motif de la validation (seul le rejet en porte un). Seule l'implémentation factice existe.
/// </summary>
public interface ITransactionsEnAttenteApi
{
    /// <summary>Les plus anciennes d'abord.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<TransactionEnAttente>> ListerAsync(Validateur comptable, CancellationToken ct);

    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IssueDecision> DeciderAsync(Validateur comptable, Guid transactionId, DecisionTransaction decision, string motif, CancellationToken ct);
}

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
public sealed record TransactionEnAttente(
    Guid Id,
    string Reference,
    string Compte,
    string Client,
    string Operation,
    decimal Montant,
    string SaisiePar,
    DateTimeOffset SaisieLe);
