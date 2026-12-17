namespace StarBank.BackOffice.Conseil.ApiCore;

/// <summary>
/// Portefeuille du conseiller.
/// ENDPOINT MANQUANT dans l'API Core : GET /api/clients existe mais renvoie tous les clients de la banque,
/// sans filtre ni pagination, sans type de client, encours, accès en ligne ni dernière opération.
/// Route attendue : GET /api/conseillers/{id}/clients?filtre=&amp;q=&amp;page=&amp;taille= (et son résumé).
/// Seule l'implémentation factice existe.
/// </summary>
public interface IClientsApi
{
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<PortefeuilleClients> ListerPortefeuilleAsync(Guid conseillerId, RechercheClients recherche, CancellationToken ct);

    /// <summary>Demandes d'accès en ligne en attente (pastille du menu « Accès en ligne »).</summary>
    Task<int> DemandesAccesEnAttenteAsync(Guid conseillerId, CancellationToken ct);
}

public enum FiltreClients { Tous, Particuliers, Professionnels, AccesActif, AccesGele, SansAcces }

public enum TypeClient { Particulier, Professionnel }

public enum AccesEnLigne { Actif, Gele, SansAcces }

/// <param name="Texte">Nom ou numéro client ; null pour aucun.</param>
/// <param name="Page">À partir de 1 ; l'API ramène une page trop grande à la dernière.</param>
public sealed record RechercheClients(FiltreClients Filtre, string? Texte, int Page, int Taille);

/// <param name="Prenom">Vide pour un professionnel (Nom = raison sociale).</param>
public sealed record ClientResume(
    Guid Id,
    string Prenom,
    string Nom,
    TypeClient Type,
    string NumeroClient,
    int NombreComptes,
    decimal Encours,
    AccesEnLigne Acces,
    DateTimeOffset? DerniereOperation)
{
    public string NomComplet => string.IsNullOrWhiteSpace(Prenom) ? Nom : $"{Prenom} {Nom}";
}

/// <summary>Chiffres du portefeuille entier (indépendants du filtre).</summary>
public sealed record ResumePortefeuille(
    int Clients,
    int NouveauxClientsMois,
    decimal Encours,
    decimal VariationEncoursMensuellePourcent,
    int ComptesOuvertsMois,
    int ComptesEpargneOuvertsMois,
    int AccesEnLigneActifs,
    int DemandesAccesEnAttente);

/// <param name="Total">Nombre de clients correspondant au filtre et à la recherche.</param>
/// <param name="Page">Page effectivement renvoyée.</param>
public sealed record PortefeuilleClients(
    ResumePortefeuille Resume,
    IReadOnlyList<ClientResume> Clients,
    int Total,
    int Page,
    int Taille);
