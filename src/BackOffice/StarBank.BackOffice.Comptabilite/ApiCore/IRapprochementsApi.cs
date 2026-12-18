namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Rapprochement des écritures de la banque avec les relevés externes (chambre de compensation, correspondant bancaire).
/// ENDPOINTS MANQUANTS dans l'API Core, qui ne connaît ni les relevés externes ni leur rapprochement :
/// <list type="bullet">
/// <item>GET /api/rapprochements?source=compensation|correspondant : dernier relevé reçu, lignes appariées avec les écritures
/// (référence interne et externe, montants des deux côtés, statut, justification) ;</item>
/// <item>POST /api/rapprochements/lignes/{id}/justifier (motif 20 à 500 caractères), tracé au journal d'audit avec l'auteur ;</item>
/// <item>l'import des relevés (fichier de la compensation, relevé MT940 ou CSV du correspondant) et l'appariement automatique.</item>
/// </list>
/// Seule l'implémentation factice existe.
/// </summary>
public interface IRapprochementsApi
{
    /// <summary>Dernier relevé reçu de la source, avec toutes ses lignes (la recherche et le filtre s'appliquent côté écran).</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ReleveRapproche> LireAsync(Validateur comptable, SourceReleve source, CancellationToken ct);

    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<IssueJustification> JustifierAsync(Validateur comptable, Guid ligne, string motif, CancellationToken ct);
}

public enum SourceReleve { Compensation, Correspondant }

public enum StatutRapprochement
{
    /// <summary>Même référence, même montant des deux côtés.</summary>
    Rapprochee,
    /// <summary>Appariée, mais les montants diffèrent.</summary>
    EcartMontant,
    /// <summary>Écriture de la banque absente du relevé.</summary>
    AbsenteDuReleve,
    /// <summary>Ligne du relevé sans écriture dans la banque.</summary>
    AbsenteDesEcritures,
    /// <summary>Écart expliqué par un comptable (motif enregistré).</summary>
    Justifiee,
}

/// <param name="ReferenceInterne">Référence de l'écriture (TRX-…), nulle si la ligne n'existe que dans le relevé.</param>
/// <param name="ReferenceExterne">Référence du relevé, nulle si l'écriture n'y figure pas.</param>
/// <param name="MontantBanque">Montant dans les écritures (signé : négatif au débit), nul si absent.</param>
/// <param name="MontantReleve">Montant du relevé (signé), nul si absent.</param>
/// <param name="StatutInitial">Statut avant justification (écart d'origine), pour une ligne justifiée.</param>
public sealed record LigneRapprochement(
    Guid Id,
    string? ReferenceInterne,
    string? ReferenceExterne,
    string Libelle,
    DateOnly DateValeur,
    decimal? MontantBanque,
    decimal? MontantReleve,
    StatutRapprochement Statut,
    StatutRapprochement? StatutInitial = null,
    string? JustifiePar = null,
    DateTimeOffset? JustifieLe = null,
    string? Motif = null)
{
    /// <summary>Relevé moins banque ; un côté absent compte pour zéro.</summary>
    public decimal Ecart => (MontantReleve ?? 0m) - (MontantBanque ?? 0m);

    public bool AExpliquer => Statut is StatutRapprochement.EcartMontant or StatutRapprochement.AbsenteDuReleve or StatutRapprochement.AbsenteDesEcritures;
}

/// <param name="Correspondant">Libellé de la contrepartie (ex. « Chambre de compensation SICA-UEMOA »).</param>
public sealed record ReleveRapproche(
    SourceReleve Source,
    string Correspondant,
    string ReferenceReleve,
    DateOnly DateReleve,
    DateTimeOffset RecuLe,
    decimal SoldeBanque,
    decimal SoldeReleve,
    IReadOnlyList<LigneRapprochement> Lignes);

public enum IssueJustification
{
    Faite,
    Introuvable,
    /// <summary>La ligne n'a pas (ou plus) d'écart à expliquer : déjà rapprochée ou déjà justifiée.</summary>
    RienAJustifier,
}
