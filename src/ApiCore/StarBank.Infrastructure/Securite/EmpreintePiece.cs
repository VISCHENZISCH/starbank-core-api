using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.Application.Abstractions;

namespace StarBank.Infrastructure.Securite;

public sealed class EmpreintePiece(IOptions<PiecesOptions> options) : IEmpreintePiece
{
    private readonly byte[] _cle = options.Value.CleOctets();

    public string Calculer(string numeroNormalise) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_cle, Encoding.UTF8.GetBytes(numeroNormalise)));

    public bool Correspond(string numeroNormalise, string empreinte) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Calculer(numeroNormalise)), Encoding.ASCII.GetBytes(empreinte.ToLowerInvariant()));
}
