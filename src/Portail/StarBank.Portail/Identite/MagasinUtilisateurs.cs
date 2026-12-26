using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using StarBank.Portail.Donnees;

namespace StarBank.Portail.Identite;

/// <summary>Magasin d'Identity, avec le secret de double authentification chiffré (il est en clair par défaut).</summary>
public class MagasinUtilisateurs(PortailDbContext db, IDataProtectionProvider protection)
    : UserOnlyStore<Utilisateur, PortailDbContext, Guid>(db)
{
    private readonly IDataProtector _protecteur = protection.CreateProtector("StarBank.Portail.SecondFacteur");

    public override Task SetAuthenticatorKeyAsync(Utilisateur user, string key, CancellationToken cancellationToken) =>
        base.SetAuthenticatorKeyAsync(user, _protecteur.Protect(key), cancellationToken);

    public override async Task<string?> GetAuthenticatorKeyAsync(Utilisateur user, CancellationToken cancellationToken)
    {
        if (await base.GetAuthenticatorKeyAsync(user, cancellationToken) is not { } chiffre) return null;
        try { return _protecteur.Unprotect(chiffre); }
        catch (CryptographicException) { return null; } // clés perdues : le code est refusé, le client se réactive
    }
}
