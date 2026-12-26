namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Répartition des clients entre les conseillers (api/admin/portefeuilles), réservée à l'administrateur.
/// Implémentation HTTP : <see cref="HttpPortefeuillesApi"/> ; factice (ApiCore:Factices:Administration) : <see cref="FakePortefeuillesApi"/>.
/// </summary>
public interface IPortefeuillesApi
{
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<RepartitionClients> LireAsync(CancellationToken ct);

    /// <summary>Donne tous les clients de l'un à l'autre (motif de 20 à 500 caractères, tracé dans l'audit).</summary>
    /// <param name="de">Employé qui suit ces clients ; null pour les clients sans conseiller.</param>
    /// <exception cref="Commun.ApiCore.ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<ResultatTransfert> TransfererAsync(Guid? de, Guid vers, string motif, CancellationToken ct);
}

/// <param name="SansConseiller">Clients que personne ne suit.</param>
/// <param name="Portefeuilles">Conseillers actifs, et employés qui gardent des clients après un départ ou un changement de rôle.</param>
public sealed record RepartitionClients(int SansConseiller, IReadOnlyList<PortefeuilleConseiller> Portefeuilles);

public sealed record PortefeuilleConseiller(Guid EmployeId, string Matricule, string Nom, string Login, string Role, bool Actif, int Clients)
{
    /// <summary>Peut recevoir et suivre des clients.</summary>
    public bool ConseillerActif => Actif && Role == Commun.Securite.RolesApi.Conseiller;
}

/// <param name="Refus">Raison du refus, à montrer à l'administrateur ; null si le transfert est fait.</param>
public sealed record ResultatTransfert(int Clients, string? Refus = null);
