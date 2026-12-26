using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace StarBank.Portail.Identite;

/// <summary>Empreinte d'un code d'activation. L'API doit la calculer de la même façon, avec la même clé.</summary>
public class EmpreinteCode(IOptions<PortailOptions> options)
{
    private readonly byte[] _cle = options.Value.CleOctets() ?? throw new InvalidOperationException("Portail:CleCodes est absente ou invalide.");

    public string Calculer(Guid clientId, string code) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_cle, Encoding.UTF8.GetBytes($"PORTAIL:{clientId:N}:{code}")));

    public bool Correspond(Guid clientId, string code, string empreinte) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Calculer(clientId, code)), Encoding.ASCII.GetBytes(empreinte));
}
