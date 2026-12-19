using StarBank.Domain.Entities;

namespace StarBank.Application.Abstractions;

public record JetonAcces(string Jeton, DateTime Expiration);

public interface IJetonService
{
    /// <summary>Jeton d'accès portant l'identifiant de session (revendication sid).</summary>
    JetonAcces Generer(Employe employe, Guid sessionId);
}
