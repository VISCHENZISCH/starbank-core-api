using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StarBank.Application.Auth;
using StarBank.Domain.Entities;

namespace StarBank.Api.Securite;

/// <summary>
/// Jeton de défi : même clé que le jeton d'accès mais audience distincte, donc jamais accepté par le schéma Bearer.
/// Claims : sub, ver (VersionJeton) et etape.
/// </summary>
public class DefiService(IOptions<JwtOptions> options, TimeProvider horloge) : IDefiService
{
    public const string Audience = "starbank-defi";
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(5);

    private readonly JsonWebTokenHandler _handler = new();

    public DefiGenere Generer(Employe employe, string etape)
    {
        var o = options.Value;
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var expiration = maintenant.Add(Duree);

        var jeton = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Emetteur,
            Audience = Audience,
            IssuedAt = maintenant,
            NotBefore = maintenant,
            Expires = expiration,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(o.CleOctets()), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = employe.Id.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                [Revendications.VersionJeton] = employe.VersionJeton,
                [Revendications.Etape] = etape
            }
        });
        return new DefiGenere(jeton, expiration);
    }

    public async Task<DefiValide?> ValiderAsync(string jeton)
    {
        var o = options.Value;
        var resultat = await _handler.ValidateTokenAsync(jeton, new TokenValidationParameters
        {
            ValidIssuer = o.Emetteur,
            ValidAudience = Audience,
            IssuerSigningKey = new SymmetricSecurityKey(o.CleOctets()),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            // Horloge injectée (testable) et aucune tolérance : 5 minutes, pas une de plus.
            LifetimeValidator = (debut, fin, _, _) =>
            {
                var maintenant = horloge.GetUtcNow().UtcDateTime;
                return debut is not null && fin is not null && maintenant >= debut && maintenant < fin;
            },
            ClockSkew = TimeSpan.Zero
        });
        if (!resultat.IsValid) return null;

        var identite = resultat.ClaimsIdentity;
        if (!Guid.TryParse(identite.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
            || !int.TryParse(identite.FindFirst(Revendications.VersionJeton)?.Value, out var version)
            || identite.FindFirst(Revendications.Etape)?.Value is not { } etape)
            return null;
        return new DefiValide(id, version, etape);
    }
}
