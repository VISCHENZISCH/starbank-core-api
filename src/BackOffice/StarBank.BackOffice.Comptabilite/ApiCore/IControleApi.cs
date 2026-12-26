namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Contrôle interne (api/controle) : soldes recalculés à partir des opérations, écarts de caisse et caisses jamais clôturées.
/// Implémentation HTTP : <see cref="HttpControleApi"/> ; factice (ApiCore:Factices:Controle) : <see cref="FakeControleApi"/>.
/// </summary>
public interface IControleApi
{
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ControleInterne> LireAsync(CancellationToken ct);

    /// <summary>Soldes faux du dernier contrôle automatique et caisses à traiter : lecture légère, pour la pastille du menu.</summary>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<int> CompterAsync(CancellationToken ct);

    /// <summary>Explique un écart de caisse (motif de 20 à 500 caractères, tracé dans l'audit).</summary>
    /// <returns>null si c'est fait ; sinon la raison du refus, à montrer au comptable.</returns>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<string?> ExpliquerAsync(Validateur comptable, Guid caisse, string motif, CancellationToken ct);

    /// <summary>Clôture la caisse d'un guichetier absent, pour un jour passé (espèces comptées et motif, tracés dans l'audit).</summary>
    /// <returns>null si c'est fait ; sinon la raison du refus, à montrer au comptable.</returns>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<string?> CloturerAsync(Validateur comptable, Guid caisse, decimal comptees, string motif, CancellationToken ct);
}

/// <param name="NombreSoldesFaux">Total ; <paramref name="SoldesFaux"/> s'arrête aux 200 premiers.</param>
public sealed record ControleInterne(
    DateTimeOffset VerifieLe, int Comptes, int NombreSoldesFaux, IReadOnlyList<SoldeFaux> SoldesFaux,
    IReadOnlyList<CaisseControlee> Caisses, ControleAutomatique? DernierControle);

public sealed record ControleAutomatique(DateTimeOffset FaitLe, int Comptes, int SoldesFaux);

/// <param name="Solde">Solde enregistré sur le compte.</param>
/// <param name="SoldeCalcule">Somme des opérations exécutées ou validées.</param>
public sealed record SoldeFaux(string NumeroCompte, string Client, decimal Solde, decimal SoldeCalcule);

public enum EtatCaisseControlee { AExpliquer, NonCloturee, Expliquee }

/// <param name="ClotureePar">Comptable qui a clôturé à la place du guichetier absent ; null si le guichetier l'a fait.</param>
public sealed record CaisseControlee(
    Guid Id, DateOnly Jour, string Guichetier, EtatCaisseControlee Etat, decimal? EspecesAttendues, decimal? EspecesComptees,
    string? Motif = null, string? ExpliquePar = null, DateTimeOffset? ExpliqueLe = null, string? ClotureePar = null)
{
    /// <summary>Négatif : il manque de l'argent.</summary>
    public decimal? Ecart => EspecesComptees - EspecesAttendues;
}
