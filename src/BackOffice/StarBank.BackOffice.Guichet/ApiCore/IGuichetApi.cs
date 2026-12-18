namespace StarBank.BackOffice.Guichet.ApiCore;

/// <summary>
/// Opérations au guichet : caisse du jour, recherche d'un compte, dépôt et retrait d'espèces.
/// L'API Core expose POST /api/transactions (Type Depot|Retrait, Montant, Libelle, CompteSourceId), mais toute
/// transaction y naît « EnAttente » et attend une validation. ENDPOINTS MANQUANTS ou À COMPLÉTER :
/// <list type="bullet">
/// <item>la règle du seuil : exécution immédiate jusqu'à 1 000 000 F, attente de validation au-delà (quatre yeux) ;</item>
/// <item>la clé d'idempotence (un double envoi ne doit pas créer deux opérations) ;</item>
/// <item>le contrôle de la pièce présentée pour un retrait (type et numéro comparés à la pièce enregistrée du titulaire) ;</item>
/// <item>la recherche d'un compte par numéro ou nom du titulaire (GET /api/comptes?q=), avec titulaire, solde et statut ;</item>
/// <item>la caisse du jour d'un guichetier (GET /api/guichet/caisse?jour=) : fonds d'ouverture, opérations saisies, statut ;</item>
/// <item>le lien avec la liste « Transactions en attente » de la comptabilité : l'opération au-delà du seuil doit y apparaître
/// (GET /api/transactions?statut=EnAttente, voir le module Comptabilité). Les deux modules factices sont indépendants.</item>
/// </list>
/// Seule l'implémentation factice existe.
/// </summary>
public interface IGuichetApi
{
    /// <summary>Opérations saisies aujourd'hui (heure de l'agence) par ce guichetier, les plus récentes d'abord.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<CaisseDuJour> LireCaisseAsync(Guichetier guichetier, CancellationToken ct);

    /// <summary>Comptes dont le numéro ou le titulaire contient le texte (sans tenir compte de la casse ni des accents) ; tous si texte nul.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IReadOnlyList<CompteGuichet>> RechercherComptesAsync(Guichetier guichetier, string? texte, CancellationToken ct);

    /// <summary>Null si le compte n'existe pas.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<CompteGuichet?> LireCompteAsync(Guichetier guichetier, string numero, CancellationToken ct);

    /// <summary>
    /// Enregistre un dépôt ou un retrait. Idempotent : la même <see cref="DemandeOperation.Cle"/> renvoie le même résultat.
    /// Au-delà de <see cref="ReglesGuichet.SeuilValidation"/>, l'opération attend la validation de la comptabilité.
    /// </summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ResultatOperation> EnregistrerAsync(Guichetier guichetier, DemandeOperation demande, CancellationToken ct);
}

/// <summary>Règles du guichet, communes à la validation de l'écran et à l'API factice.</summary>
public static class ReglesGuichet
{
    /// <summary>Au-delà, l'opération part en attente de validation par la comptabilité (principe des quatre yeux).</summary>
    public const decimal SeuilValidation = 1_000_000m;
    public const decimal MontantMinimum = 1_000m;
    /// <summary>Au-delà, l'opération passe par un virement, pas par la caisse.</summary>
    public const decimal MontantMaximum = 50_000_000m;
    public const int MotifMin = 20;
    public const int MotifMax = 500;
    public const int NumeroPieceMin = 5;
    public const int NumeroPieceMax = 20;
}

/// <summary>Employé du guichet : identifiant pour les droits, identifiant de connexion pour le journal.</summary>
public sealed record Guichetier(Guid Id, string Login);

public enum SensGuichet { Depot, Retrait }

public enum TypeCompteGuichet { Courant, Epargne, Professionnel }

public enum StatutCompteGuichet { Actif, Bloque }

public enum TypePiece { CarteIdentite, Passeport, CarteConsulaire }

/// <summary>Pièce enregistrée du titulaire : seulement son type et ses 4 derniers caractères (donnée personnelle).</summary>
public sealed record PieceEnregistree(TypePiece Type, string Fin);

/// <param name="Titulaire">Nom complet ou raison sociale.</param>
public sealed record CompteGuichet(
    string Numero,
    string Titulaire,
    TypeCompteGuichet Type,
    decimal Solde,
    StatutCompteGuichet Statut,
    PieceEnregistree Piece);

/// <summary>Pièce présentée au guichet pour un retrait.</summary>
public sealed record PiecePresentee(TypePiece Type, string Numero);

/// <param name="Cle">Clé d'idempotence, tirée à la vérification.</param>
/// <param name="Piece">Obligatoire pour un retrait, absente pour un dépôt.</param>
public sealed record DemandeOperation(Guid Cle, string Compte, SensGuichet Sens, decimal Montant, string? Motif, PiecePresentee? Piece);

public enum IssueOperation
{
    /// <summary>Exécutée : le solde est mis à jour.</summary>
    Executee,
    /// <summary>Au-delà du seuil : enregistrée, en attente de validation par la comptabilité.</summary>
    EnAttente,
    Introuvable,
    /// <summary>Refusée par l'API (compte bloqué, solde insuffisant, pièce non conforme…).</summary>
    Refusee,
}

/// <param name="Refus">Raison lisible par l'employé, quand l'API refuse.</param>
public sealed record ResultatOperation(IssueOperation Issue, string? Reference = null, decimal? NouveauSolde = null, string? Refus = null);

public enum StatutOperationGuichet { Executee, EnAttente, Validee, Rejetee }

/// <param name="Motif">Motif saisi au guichet (facultatif sous le seuil).</param>
/// <param name="MotifRejet">Motif de la comptabilité quand elle a rejeté l'opération.</param>
public sealed record OperationGuichet(
    string Reference,
    string Compte,
    string Titulaire,
    SensGuichet Sens,
    decimal Montant,
    StatutOperationGuichet Statut,
    DateTimeOffset SaisieLe,
    string? Motif,
    string? MotifRejet = null);

/// <param name="FondsOuverture">Espèces remises au guichetier à l'ouverture de la caisse.</param>
public sealed record CaisseDuJour(DateOnly Jour, decimal FondsOuverture, IReadOnlyList<OperationGuichet> Operations);
