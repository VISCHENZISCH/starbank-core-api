namespace StarBank.BackOffice.Conseil.ApiCore;

/// <summary>
/// Demandes d'ouverture de compte faites sur le site public, communes à tous les conseillers. Une demande s'accepte en créant le
/// client (<see cref="IClientsApi.CreerClientAsync"/> avec <see cref="DemandeClient.DemandeId"/>).
/// </summary>
public interface IOuverturesApi
{
    /// <summary>Demandes en attente, les plus anciennes d'abord. Route : GET /api/ouvertures.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<OuverturesEnAttente> ListerAsync(CancellationToken ct);

    /// <summary>Pastille du menu. Route : GET /api/ouvertures/nombre.</summary>
    Task<int> CompterAsync(CancellationToken ct);

    /// <summary>Route : GET /api/ouvertures/{id}.</summary>
    /// <returns>null si la demande n'existe pas ou a déjà été traitée.</returns>
    Task<Ouverture?> LireAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Refuse la demande ; le demandeur est prévenu par e-mail, sans le motif. Route : POST /api/ouvertures/{id}/refus, corps DecisionAcces.
    /// </summary>
    /// <returns><see cref="ResultatAcces.SansEffet"/> si un autre conseiller l'a déjà traitée.</returns>
    Task<ResultatAcces> RefuserAsync(Guid id, string motif, CancellationToken ct);
}

/// <summary>Ce que le demandeur a déclaré ; rien n'est vérifié.</summary>
/// <param name="Telephone">Chiffres seulement, avec ou sans l'indicatif.</param>
public sealed record Ouverture(
    Guid Id, string Reference, Civilite? Civilite, string Prenom, string Nom, DateOnly? DateNaissance, string Email, string Telephone,
    string Ville, DateTimeOffset Recue)
{
    public string NomComplet => $"{Prenom} {Nom}";
}

/// <param name="Total">Toutes les demandes en attente ; la liste s'arrête à 200.</param>
public sealed record OuverturesEnAttente(int Total, IReadOnlyList<Ouverture> Demandes);
