namespace StarBank.BackOffice.Conseil.ApiCore;

/// <summary>
/// Portefeuille du conseiller, via l'API Core : <see cref="HttpClientsApi"/> (réel) ou <see cref="FakeClientsApi"/> (démonstration).
/// Un conseiller passe son propre identifiant ; l'administrateur passe l'identifiant nul (00000000-0000-0000-0000-000000000000)
/// pour voir tous les portefeuilles. Tout client ou compte hors portefeuille est introuvable (404).
/// Route de la liste : GET /api/conseillers/{id}/clients?filtre=&amp;q=&amp;page=&amp;taille= (filtre : Tous, Particuliers, Professionnels,
/// AccesActif, AccesGele, SansAcces), avec le résumé du portefeuille.
/// </summary>
public interface IClientsApi
{
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<PortefeuilleClients> ListerPortefeuilleAsync(Guid conseillerId, RechercheClients recherche, CancellationToken ct);

    /// <summary>Demandes d'accès en ligne en attente (pastille du menu « Accès en ligne »).</summary>
    Task<int> DemandesAccesEnAttenteAsync(Guid conseillerId, CancellationToken ct);

    /// <summary>
    /// Fiche d'un client du portefeuille. La consultation est inscrite au journal de la fiche.
    /// Route : GET /api/conseillers/{id}/clients/{clientId}.
    /// </summary>
    /// <returns>null si le client n'existe pas ou n'est pas dans le portefeuille du conseiller.</returns>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<FicheClient?> LireFicheAsync(Acteur conseiller, Guid clientId, CancellationToken ct);

    /// <summary>
    /// Gèle ou réactive l'accès en ligne ; le motif et l'auteur sont inscrits au journal d'audit.
    /// Routes : POST /api/clients/{clientId}/acces-en-ligne/gel (et /reactivation), corps DecisionAcces (Motif de 20 à 500 caractères).
    /// </summary>
    /// <returns>Résultat ; <see cref="ResultatAcces.Introuvable"/> hors du portefeuille ; <see cref="ResultatAcces.SansEffet"/> si l'accès
    /// n'existe pas ou est déjà dans l'état demandé (409 AccesInexistant, AccesDejaGele, AccesDejaActif).</returns>
    Task<ResultatAcces> ChangerAccesEnLigneAsync(Acteur conseiller, Guid clientId, DecisionAcces decision, string motif, CancellationToken ct);

    /// <summary>
    /// Ouvre un compte pour un client du portefeuille ; le dépôt initial reste à confirmer au guichet.
    /// Route : POST /api/comptes, corps OuvertureCompte (ClientId, Type, Devise, Intitule, DepotInitial, Origine Especes|Virement,
    /// CompteSource, Justificatif, Motif) et en-tête Idempotency-Key. En espèces, le compte reste à 0 avec un dépôt initial attendu
    /// au guichet ; par virement, la transaction est saisie tout de suite. 422 (type incohérent, compte source invalide, solde
    /// insuffisant, clé déjà utilisée…) et 400 (champ invalide) donnent <see cref="IssueOuverture.Refuse"/> avec la raison de l'API.
    /// Deux demandes portant la même <see cref="DemandeOuverture.Cle"/> n'ouvrent qu'un seul compte.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ResultatOuverture> OuvrirCompteAsync(Acteur conseiller, DemandeOuverture demande, CancellationToken ct);

    /// <summary>
    /// Crée un client dans le portefeuille du conseiller et ouvre son compte principal (un client a toujours au moins un compte).
    /// Route : POST /api/clients, corps NouveauClient (type, identité, pièce, RCCM, coordonnées, compte principal) et en-tête
    /// Idempotency-Key. 409 de code Doublon (même téléphone, e-mail ou pièce) donne <see cref="IssueCreationClient.Doublon"/>
    /// avec le client existant ; 422 et 400 donnent <see cref="IssueCreationClient.Refuse"/> avec la raison de l'API.
    /// Deux demandes portant la même <see cref="DemandeClient.Cle"/> ne créent qu'un seul client. Aucun ConseillerId n'est envoyé :
    /// l'API range le client chez le conseiller connecté ; créé par un administrateur, il reste sans conseiller attitré.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ResultatCreationClient> CreerClientAsync(Acteur conseiller, DemandeClient demande, CancellationToken ct);

    /// <summary>
    /// Comptes des clients du portefeuille, filtrés et paginés.
    /// Route : GET /api/conseillers/{id}/comptes?type=&amp;statut=&amp;q=&amp;page=&amp;taille=.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<PortefeuilleComptes> ListerComptesAsync(Guid conseillerId, RechercheComptes recherche, CancellationToken ct);

    /// <summary>
    /// Détail d'un compte du portefeuille : solde, titulaire, opérations récentes.
    /// Route : GET /api/conseillers/{id}/comptes/{numero}.
    /// </summary>
    /// <returns>null si le compte n'existe pas ou n'appartient pas à un client du portefeuille.</returns>
    Task<DetailCompte?> LireCompteAsync(Acteur conseiller, string numero, CancellationToken ct);

    /// <summary>
    /// Enregistre un virement depuis un compte du portefeuille ; un comptable le valide avant tout mouvement.
    /// Route : POST /api/transactions, corps NouvelleTransaction (Type Virement, numéro et nom du bénéficiaire, Cle).
    /// 422 et 400 donnent <see cref="IssueVirement.Refuse"/> avec la raison de l'API ; deux envois de la même clé ne font qu'un virement.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ResultatVirement> VirerAsync(Acteur conseiller, DemandeVirement demande, CancellationToken ct);

    /// <summary>
    /// Accès en ligne du portefeuille : chiffres, demandes en attente et accès actifs ou gelés (paginés).
    /// Route : GET /api/conseillers/{id}/acces-en-ligne?etat=Actifs|Geles&amp;q=&amp;page=&amp;taille= (les demandes en attente
    /// et les chiffres sont dans la réponse) ; la pastille du menu : GET /api/conseillers/{id}/demandes-acces/nombre.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<PortefeuilleAcces> ListerAccesAsync(Guid conseillerId, RechercheAcces recherche, CancellationToken ct);

    /// <summary>
    /// Active l'accès demandé (code d'activation envoyé par e-mail) ou refuse la demande ; motif et auteur au journal d'audit.
    /// Routes : POST /api/demandes-acces/{id}/activation (et /refus), corps DecisionAcces (Motif). Une activation sans adresse e-mail,
    /// ou moins de 24 h après son changement, est refusée par l'API (422 CourrielManquant, CourrielRecent) : l'erreur reste une <see cref="Commun.ApiCore.ApiCoreException"/>.
    /// </summary>
    /// <returns><see cref="ResultatAcces.Introuvable"/> hors du portefeuille ; <see cref="ResultatAcces.SansEffet"/> si déjà traitée.</returns>
    Task<ResultatAcces> TraiterDemandeAccesAsync(Acteur conseiller, Guid demandeId, DecisionDemande decision, string motif, CancellationToken ct);

    /// <summary>
    /// Envoie un nouveau code d'activation par e-mail (l'ancien cesse de fonctionner) ; inscrit au journal de la fiche.
    /// Route : POST /api/clients/{clientId}/acces-en-ligne/nouveau-code (sans corps).
    /// </summary>
    /// <returns><see cref="ResultatAcces.SansEffet"/> si l'accès n'est pas actif.</returns>
    Task<ResultatAcces> EnvoyerNouveauCodeAsync(Acteur conseiller, Guid clientId, CancellationToken ct);

    /// <summary>
    /// Bloque ou débloque un compte du portefeuille ; le motif et l'auteur sont inscrits au journal d'audit.
    /// Routes : POST /api/comptes/{compteId}/bloquer (et /debloquer), corps DecisionAcces (Motif de 20 à 500 caractères) ;
    /// {compteId} est l'identifiant du compte (<see cref="CompteResume.Id"/>), pas son numéro.
    /// </summary>
    /// <returns><see cref="ResultatAcces.Introuvable"/> hors du portefeuille ; <see cref="ResultatAcces.SansEffet"/> si le compte est
    /// déjà dans l'état demandé (409 SansEffet).</returns>
    Task<ResultatAcces> ChangerBlocageCompteAsync(Acteur conseiller, Guid compteId, DecisionCompte decision, string motif, CancellationToken ct);

    /// <summary>
    /// Crée une demande d'accès en ligne au nom du client, reçue en agence (canal « Agence »).
    /// Route : POST /api/clients/{clientId}/demandes-acces (sans corps) : 201, ou 409 AccesExistant / DemandeEnCours.
    /// La demande apparaît ensuite dans « Accès en ligne ».
    /// </summary>
    Task<IssueDemandeAcces> CreerDemandeAccesAsync(Acteur conseiller, Guid clientId, CancellationToken ct);

    /// <summary>
    /// Modifie les coordonnées du client ; le motif et la liste des champs changés (jamais les valeurs) vont au journal.
    /// Route : PUT /api/clients/{clientId}/coordonnees, corps ModificationCoordonnees (Telephone, Email, Adresse, Motif).
    /// </summary>
    /// <returns><see cref="ResultatAcces.SansEffet"/> si rien ne change (409 CoordonneesInchangees) ;
    /// <see cref="ResultatAcces.Doublon"/> si un autre client a déjà ce téléphone ou cet e-mail.</returns>
    Task<ResultatAcces> ModifierCoordonneesAsync(Acteur conseiller, Guid clientId, CoordonneesClient coordonnees, string motif, CancellationToken ct);
}

// ---------- Comptes ----------

/// <param name="Type">null : tous les types.</param>
/// <param name="Statut">null : tous les statuts.</param>
/// <param name="Texte">N° de compte, nom du titulaire ou n° client ; null pour aucun.</param>
public sealed record RechercheComptes(TypeCompte? Type, StatutCompte? Statut, string? Texte, int Page, int Taille);

public sealed record CompteResume(
    Guid Id,
    string Numero,
    TypeCompte Type,
    decimal Solde,
    StatutCompte Statut,
    DateOnly OuvertLe,
    Guid ClientId,
    string Titulaire,
    string NumeroClient,
    DateTimeOffset? DerniereOperation);

/// <summary>Chiffres de tous les comptes du portefeuille (indépendants du filtre).</summary>
public sealed record ResumeComptes(int Comptes, decimal Encours, int Courants, int Epargnes, int Professionnels, int Bloques);

public sealed record PortefeuilleComptes(ResumeComptes Resume, IReadOnlyList<CompteResume> Comptes, int Total, int Page, int Taille);

/// <param name="Operations">Opérations du compte, les plus récentes d'abord.</param>
public sealed record DetailCompte(CompteResume Compte, ClientResume Titulaire, IReadOnlyList<OperationClient> Operations);

// ---------- Virements ----------

/// <param name="Beneficiaire">Nom du titulaire du compte crédité, tel que le client le donne : l'API vérifie qu'il va avec le numéro.</param>
public sealed record DemandeVirement(
    Guid Cle, Guid CompteSourceId, string NumeroSource, string NumeroDestination, string Beneficiaire, decimal Montant, string Libelle);

public enum IssueVirement { Enregistre, Introuvable, Refuse }

public sealed record ResultatVirement(IssueVirement Issue, string? Reference = null, string? Refus = null);

// ---------- Accès en ligne ----------

public enum DecisionDemande { Activer, Refuser }

public enum FiltreAcces { Actifs, Geles }

/// <param name="Canal">« Application StarBank », « Agence »…</param>
public sealed record DemandeAcces(Guid Id, ClientResume Client, DateTimeOffset Recue, string Canal, bool IdentiteVerifiee);

public sealed record AccesResume(ClientResume Client, DateTimeOffset? DerniereConnexion, bool DoubleAuthentification);

public sealed record RechercheAcces(FiltreAcces Filtre, string? Texte, int Page, int Taille);

/// <param name="Demandes">Demandes en attente, les plus anciennes d'abord.</param>
/// <param name="Total">Accès correspondant au filtre et à la recherche.</param>
public sealed record PortefeuilleAcces(
    int Actifs,
    int Geles,
    IReadOnlyList<DemandeAcces> Demandes,
    IReadOnlyList<AccesResume> Acces,
    int Total,
    int Page,
    int Taille);

public enum Civilite { Monsieur, Madame }

public enum PieceIdentite { CarteIdentite, Passeport, Cip, CarteSejour, CarteConsulaire }

/// <param name="Prenom">Vide pour un professionnel.</param>
/// <param name="Nom">Nom de famille, ou raison sociale pour un professionnel.</param>
/// <param name="Telephone">Normalisé : « +229 01 97 45 45 12 ».</param>
/// <param name="Cle">Clé d'idempotence choisie par le back-office.</param>
/// <param name="Civilite">Particulier seulement ; null si elle n'a pas été demandée.</param>
/// <param name="DemandeId">Demande d'ouverture du site que cette création accepte : l'accès en ligne est ouvert et le code envoyé.</param>
public sealed record DemandeClient(
    Guid Cle,
    TypeClient Type,
    string Prenom,
    string Nom,
    DateOnly? DateNaissance,
    PieceIdentite? Piece,
    string? NumeroPiece,
    string? Rccm,
    string Telephone,
    string? Email,
    string Adresse,
    TypeCompte ComptePrincipal,
    string Devise,
    Civilite? Civilite = null,
    Guid? DemandeId = null);

public enum IssueCreationClient { Cree, Doublon, Refuse }

/// <param name="Existant">Pour un doublon : le client qui a déjà ce téléphone, cet e-mail ou cette pièce.</param>
/// <param name="Champ">Pour un doublon : « téléphone », « e-mail » ou « pièce d'identité ».</param>
public sealed record ResultatCreationClient(
    IssueCreationClient Issue,
    Guid? ClientId = null,
    string? NumeroClient = null,
    string? Compte = null,
    ClientResume? Existant = null,
    string? Champ = null,
    string? Refus = null);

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

public enum DecisionCompte { Bloquer, Debloquer }

/// <summary>Issue de la création d'une demande d'accès en agence : 409 AccesExistant et DemandeEnCours se distinguent.</summary>
public enum IssueDemandeAcces { Creee, Introuvable, AccesExistant, DemandeEnCours }

public enum ResultatAcces { Fait, Introuvable, SansEffet, Doublon }

public enum TypeCompte { Courant, Epargne, Professionnel }

public enum StatutCompte { Actif, Bloque, Cloture }

public enum SensMouvement { Credit, Debit }

public sealed record CompteClient(Guid Id, string Numero, TypeCompte Type, decimal Solde, StatutCompte Statut, DateOnly OuvertLe);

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
