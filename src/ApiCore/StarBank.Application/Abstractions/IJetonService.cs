using StarBank.Domain.Entities;

namespace StarBank.Application.Abstractions;

public record JetonAcces(string Jeton, DateTime Expiration);

public interface IJetonService
{
    JetonAcces Generer(Employe employe);
}
