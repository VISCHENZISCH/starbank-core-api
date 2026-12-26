using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.Application.Abstractions;

namespace StarBank.Infrastructure.Portail;

/// <summary>
/// Même calcul que StarBank.Portail.Identite.EmpreinteCode (vérifié par un test de contrat). Tant que l'espace client n'est pas
/// relié, personne ne vérifie les codes : l'empreinte est faite avec la clé des pièces, et ne vaudra rien une fois le portail en place.
/// </summary>
public sealed class EmpreinteCode(IOptions<PortailOptions> options, IEmpreintePiece pieces) : IEmpreinteCode
{
    private readonly byte[]? _cle = string.IsNullOrWhiteSpace(options.Value.CleCodes) ? null : Convert.FromBase64String(options.Value.CleCodes);

    public string Calculer(Guid clientId, string code)
    {
        var texte = $"PORTAIL:{clientId:N}:{code}";
        return _cle is null ? pieces.Calculer(texte) : Convert.ToHexStringLower(HMACSHA256.HashData(_cle, Encoding.UTF8.GetBytes(texte)));
    }
}
