namespace StarBank.BackOffice.Commun.ApiCore.Avatars;

/// <summary>
/// Image de chaque employé, gardée par l'API Core (api/avatars). Implémentation HTTP : <see cref="HttpAvatarsApi"/> ;
/// implémentation factice (ApiCore:Factices:Avatars) : <see cref="FakeAvatarsApi"/>.
/// </summary>
public interface IAvatarsApi
{
    /// <summary>Employés qui ont choisi un dessin ou envoyé leur photo ; les autres n'y sont pas.</summary>
    Task<IReadOnlyList<ChoixAvatar>> ListerAsync(CancellationToken ct);

    /// <summary>Null si l'employé n'a pas (ou plus) de photo.</summary>
    Task<PhotoEmploye?> LirePhotoAsync(Guid employeId, CancellationToken ct);

    /// <param name="moi">L'employé connecté ; l'API le lit dans son jeton.</param>
    Task ChoisirDessinAsync(Guid moi, string dessin, CancellationToken ct);

    /// <exception cref="ApiCoreException">422 : image trop lourde ou format non admis (détail à montrer à l'employé).</exception>
    Task EnvoyerPhotoAsync(Guid moi, byte[] contenu, CancellationToken ct);
}

/// <param name="Dessin">Null quand l'employé a envoyé sa photo.</param>
/// <param name="Version">Change à chaque enregistrement.</param>
public sealed record ChoixAvatar(Guid EmployeId, string? Dessin, Guid Version);

public sealed record PhotoEmploye(string Type, byte[] Contenu);
