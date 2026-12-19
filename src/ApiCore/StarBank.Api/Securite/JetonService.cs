using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StarBank.Application.Abstractions;
using StarBank.Domain.Entities;

namespace StarBank.Api.Securite;

public class JetonService(IOptions<JwtOptions> options, TimeProvider horloge) : IJetonService
{
    private readonly JsonWebTokenHandler _handler = new();

    public JetonAcces Generer(Employe employe, Guid sessionId)
    {
        var o = options.Value;
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var expiration = maintenant.AddMinutes(o.DureeMinutes);

        var jeton = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Emetteur,
            Audience = o.Audience,
            IssuedAt = maintenant,
            NotBefore = maintenant,
            Expires = expiration,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(o.CleOctets()), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = employe.Id.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                [Revendications.Login] = employe.Login,
                [Revendications.Role] = employe.Role.ToString(),
                [Revendications.Matricule] = employe.Matricule,
                [JwtRegisteredClaimNames.Sid] = sessionId.ToString(),
                [Revendications.VersionJeton] = employe.VersionJeton
            }
        });
        return new JetonAcces(jeton, expiration);
    }
}
