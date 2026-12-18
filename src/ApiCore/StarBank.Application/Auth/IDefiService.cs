using StarBank.Domain.Entities;

namespace StarBank.Application.Auth;

public record DefiGenere(string Jeton, DateTime Expiration);

public record DefiValide(Guid EmployeId, int VersionJeton, string Etape);

/// <summary>Jeton de défi : preuve que le mot de passe a été accepté, valable quelques minutes, en attente du second facteur.</summary>
public interface IDefiService
{
    DefiGenere Generer(Employe employe, string etape);

    /// <summary>Null si le jeton est invalide, falsifié, expiré ou n'est pas un jeton de défi.</summary>
    Task<DefiValide?> ValiderAsync(string jeton);
}
