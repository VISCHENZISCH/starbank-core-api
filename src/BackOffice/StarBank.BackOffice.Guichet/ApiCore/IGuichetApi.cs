namespace StarBank.BackOffice.Guichet.ApiCore;

/// <summary>
/// Opérations au guichet, via les routes api/guichet de l'API Core (XML, jeton du guichetier : chacun ne voit que sa caisse) :
/// <list type="bullet">
/// <item>GET api/guichet/caisse?jour= : caisse du jour (statut, fonds, espèces comptées, opérations saisies) ;</item>
/// <item>POST api/guichet/caisse/ouvrir et api/guichet/caisse/cloturer : ouverture avec fonds, clôture avec espèces comptées ;</item>
/// <item>GET api/guichet/comptes?q= et api/guichet/comptes/{numero} : recherche d'un compte (titulaire, solde, pièce enregistrée) ;</item>
/// <item>POST api/guichet/operations : dépôt ou retrait, avec clé d'idempotence. Jusqu'à 1 000 000 F l'opération est exécutée
/// tout de suite ; au-delà elle attend la validation de la comptabilité (quatre yeux). Aucune opération sans caisse ouverte.</item>
/// </list>
/// Un refus métier de l'API (code 422) devient une issue ou un refus lisible ; une panne reste une ApiCoreException.
/// </summary>
public interface IGuichetApi
{
    /// <summary>Caisse d'aujourd'hui (heure de l'agence) de ce guichetier : statut et opérations saisies, les plus récentes d'abord.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<CaisseDuJour> LireCaisseAsync(Guichetier guichetier, CancellationToken ct);

    /// <summary>Ouvre la caisse du jour avec ce fonds (de 0 à <see cref="ReglesGuichet.FondsMaximum"/>). Refus si elle a déjà été ouverte aujourd'hui, ou si celle d'un jour passé n'est pas clôturée.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur inattendue.</exception>
    Task<ResultatCaisse> OuvrirCaisseAsync(Guichetier guichetier, decimal fonds, CancellationToken ct);

    /// <summary>Clôture la caisse du jour avec les espèces comptées. Refus si elle n'est pas ouverte ou déjà clôturée.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur inattendue.</exception>
    Task<ResultatCaisse> CloturerCaisseAsync(Guichetier guichetier, decimal especesComptees, CancellationToken ct);

    /// <summary>Caisse d'un jour passé, avec ses opérations : celle que <see cref="CaisseDuJour.AncienneOuverte"/> signale.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<CaisseDuJour> LireAncienneCaisseAsync(Guichetier guichetier, DateOnly jour, CancellationToken ct);

    /// <summary>Clôture tardive d'une caisse oubliée. Motif de <see cref="ReglesGuichet.MotifMin"/> à <see cref="ReglesGuichet.MotifMax"/> caractères, noté dans l'audit.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur inattendue.</exception>
    Task<ResultatCaisse> CloturerAncienneCaisseAsync(Guichetier guichetier, DateOnly jour, decimal especesComptees, string motif, CancellationToken ct);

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
    /// <summary>Fonds d'ouverture de la caisse : de 0 à ce montant.</summary>
    public const decimal FondsMaximum = 100_000_000m;
    public const int MotifMin = 20;
    public const int MotifMax = 500;
    /// <summary>Numéro de pièce normalisé comme l'API (sans espaces ni tirets) : mêmes bornes que l'API Core (5 à 30).</summary>
    public const int NumeroPieceMin = 5;
    public const int NumeroPieceMax = 30;
}

/// <summary>Employé du guichet : identifiant pour les droits, identifiant de connexion pour le journal.</summary>
public sealed record Guichetier(Guid Id, string Login);

public enum SensGuichet { Depot, Retrait }

public enum TypeCompteGuichet { Courant, Epargne, Professionnel }

public enum StatutCompteGuichet { Actif, Bloque }

/// <summary>Liste commune à l'API, au Conseil et au Guichet.</summary>
public enum TypePiece { CarteIdentite, Passeport, Cip, CarteSejour, CarteConsulaire }

/// <summary>Pièce enregistrée du titulaire : seulement son type et ses 4 derniers caractères (donnée personnelle).</summary>
public sealed record PieceEnregistree(TypePiece Type, string Fin);

/// <param name="Titulaire">Nom complet ou raison sociale.</param>
/// <param name="DepotInitialAttendu">Dépôt initial en espèces attendu à l'ouverture du compte ; un dépôt exécuté l'efface. Null quand rien n'est attendu.</param>
/// <param name="Piece">Null si aucune pièce n'est enregistrée : tout retrait sera alors refusé (pièce non conforme ou non enregistrée).</param>
public sealed record CompteGuichet(
    string Numero,
    string Titulaire,
    TypeCompteGuichet Type,
    decimal Solde,
    StatutCompteGuichet Statut,
    PieceEnregistree? Piece,
    decimal? DepotInitialAttendu = null);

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
    /// <summary>Aucune caisse ouverte (ou déjà clôturée) aujourd'hui : ouvrir la caisse d'abord.</summary>
    CaisseFermee,
    /// <summary>Refusée par l'API (compte bloqué, solde insuffisant, pièce non conforme…).</summary>
    Refusee,
}

/// <param name="Refus">Raison lisible par l'employé, pour toute issue refusée (Refusee, CaisseFermee).</param>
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
    string? MotifRejet = null,
    DateTimeOffset? DecideLe = null);

public enum StatutCaisse { NonOuverte, Ouverte, Cloturee }

/// <param name="FondsOuverture">Espèces remises au guichetier à l'ouverture (0 tant que la caisse n'est pas ouverte).</param>
/// <param name="EspecesComptees">Renseignées à la clôture.</param>
/// <param name="EspecesAttenduesCloture">Espèces attendues, figées par l'API à la clôture : l'écart ne bouge plus ensuite.</param>
/// <param name="AncienneOuverte">Plus ancien jour passé dont la caisse est restée ouverte : à clôturer avant d'ouvrir celle du jour.</param>
/// <param name="EspecesAttendues">Caisse ouverte : espèces attendues à cet instant, calculées par l'API.</param>
/// <param name="Reglements">Opérations des jours précédents réglées dans cette caisse : retraits validés payés, dépôts rejetés rendus.</param>
public sealed record CaisseDuJour(
    DateOnly Jour,
    StatutCaisse Statut,
    decimal FondsOuverture,
    IReadOnlyList<OperationGuichet> Operations,
    DateTimeOffset? OuverteLe = null,
    DateTimeOffset? ClotureeLe = null,
    decimal? EspecesComptees = null,
    decimal? EspecesAttenduesCloture = null,
    DateOnly? AncienneOuverte = null,
    decimal? EspecesAttendues = null,
    IReadOnlyList<OperationGuichet>? Reglements = null);

/// <summary>Réponse à l'ouverture ou à la clôture : la caisse mise à jour, ou le refus de l'API en français.</summary>
public sealed record ResultatCaisse(CaisseDuJour? Caisse, string? Refus = null)
{
    public bool Refusee => Caisse is null;
}
