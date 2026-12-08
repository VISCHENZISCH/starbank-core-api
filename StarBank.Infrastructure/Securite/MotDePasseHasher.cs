using Microsoft.AspNetCore.Identity;
using StarBank.Application.Abstractions;
using StarBank.Domain.Entities;

namespace StarBank.Infrastructure.Securite;

/// <summary>PBKDF2 (HMAC-SHA512, sel aléatoire) via le hasher d'ASP.NET Core Identity.</summary>
public class MotDePasseHasher : IMotDePasseHasher
{
    private readonly PasswordHasher<Employe> _hasher = new();

    // Hash d'un mot de passe aléatoire jamais divulgué : sert aux vérifications de login inconnu.
    private readonly Lazy<string> _hashFactice;

    public MotDePasseHasher() =>
        _hashFactice = new(() => _hasher.HashPassword(null!, Guid.NewGuid().ToString("N")));

    public string Hasher(string motDePasse) => _hasher.HashPassword(null!, motDePasse);

    public bool Verifier(string? hash, string motDePasse)
    {
        var resultat = _hasher.VerifyHashedPassword(null!, hash ?? _hashFactice.Value, motDePasse);
        return hash is not null && resultat != PasswordVerificationResult.Failed;
    }
}
