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

    /// <summary>
    /// Fiche d'un client du portefeuille. La consultation est inscrite au journal de la fiche.
    /// ENDPOINT MANQUANT : GET /api/conseillers/{id}/clients/{clientId}.
    /// </summary>
    /// <returns>null si le client n'existe pas ou n'est pas dans le portefeuille du conseiller.</returns>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<FicheClient?> LireFicheAsync(Acteur conseiller, Guid clientId, CancellationToken ct);

    /// <summary>
    /// Gèle ou réactive l'accès en ligne ; le motif et l'auteur sont inscrits au journal d'audit.
    /// ENDPOINT MANQUANT : POST /api/clients/{clientId}/acces-en-ligne/gel (et /reactivation).
    /// </summary>
    /// <returns>Résultat ; <see cref="ResultatAcces.Introuvable"/> hors du portefeuille.</returns>
    Task<ResultatAcces> ChangerAccesEnLigneAsync(Acteur conseiller, Guid clientId, DecisionAcces decision, string motif, CancellationToken ct);

    /// <summary>
    /// Ouvre un compte pour un client du portefeuille ; le dépôt initial reste à confirmer au guichet.
    /// L'API Core expose POST /api/comptes (ClientId, Type Courant|Epargne, Devise) mais il lui manque :
    /// le type Professionnel, l'intitulé, le dépôt initial et son origine, la référence du justificatif,
    /// le motif d'audit et la clé d'idempotence. ENDPOINT À COMPLÉTER avant de brancher le client HTTP.
    /// Deux demandes portant la même <see cref="DemandeOuverture.Cle"/> n'ouvrent qu'un seul compte.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ResultatOuverture> OuvrirCompteAsync(Acteur conseiller, DemandeOuverture demande, CancellationToken ct);
}

public enum OrigineDepot { Especes, Virement }

/// <param name="CompteSource">Compte du client débité, pour un virement ; null pour des espèces.</param>
/// <param name="Cle">Clé d'idempotence choisie par le back-office (un double envoi n'ouvre pas deux comptes).</param>
public sealed record DemandeOuverture(
    Guid Cle,
    Guid ClientId,
    TypeCompte Type,
    string Intitule,
    string Devise,
    decimal DepotInitial,
    OrigineDepot Origine,
    string? CompteSource,
    string? Justificatif,
    string Motif);

public enum IssueOuverture { Ouvert, Introuvable, Refuse }

/// <param name="Numero">Numéro du compte ouvert.</param>
/// <param name="Refus">Raison lisible par l'employé, quand l'API refuse.</param>
public sealed record ResultatOuverture(IssueOuverture Issue, string? Numero = null, string? Refus = null);

/// <summary>Employé qui agit : identifiant pour les droits, identifiant de connexion pour le journal.</summary>
public sealed record Acteur(Guid Id, string Login);

public enum DecisionAcces { Geler, Reactiver }

public enum ResultatAcces { Fait, Introuvable, SansEffet }

public enum TypeCompte { Courant, Epargne, Professionnel }

public enum StatutCompte { Actif, Bloque, Cloture }

public enum SensMouvement { Credit, Debit }

public sealed record CompteClient(string Numero, TypeCompte Type, decimal Solde, StatutCompte Statut, DateOnly OuvertLe);

public sealed record OperationClient(string Libelle, DateTimeOffset Date, string Compte, decimal Montant, SensMouvement Sens);

/// <param name="ActiveLe">Date d'activation ; null sans accès.</param>
public sealed record AccesEnLigneClient(AccesEnLigne Etat, DateOnly? ActiveLe, DateTimeOffset? DerniereConnexion, bool DoubleAuthentification);

/// <summary>Coordonnées en clair : la vue les masque (Journal.Masquage).</summary>
public sealed record CoordonneesClient(string Telephone, string Email, string Adresse);

public sealed record EvenementFiche(DateTimeOffset Quand, string Auteur, string Action, bool Sensible);

/// <param name="Operations">Les plus récentes d'abord.</param>
/// <param name="Journal">Les plus récents d'abord.</param>
public sealed record FicheClient(
    ClientResume Client,
    DateOnly ClientDepuis,
    DateOnly? IdentiteVerifieeLe,
    IReadOnlyList<CompteClient> Comptes,
    IReadOnlyList<OperationClient> Operations,
    AccesEnLigneClient Acces,
    CoordonneesClient Coordonnees,
    string ConseillerReferent,
    IReadOnlyList<EvenementFiche> Journal);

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
