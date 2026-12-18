using System.Net;
using Microsoft.AspNetCore.Http;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>
/// Transmet à l'API Core l'adresse du poste de l'employé (en-tête X-Forwarded-For), pour que le quota
/// anti force brute et le journal d'audit de l'API voient le poste et non le serveur du back-office.
/// Tout X-Forwarded-For préexistant est remplacé : la valeur vient de la connexion du poste
/// (déjà corrigée par les ForwardedHeaders du back-office), jamais d'un en-tête du navigateur.
/// Hors requête HTTP (tâche de fond), aucun en-tête n'est posé.
/// </summary>
public sealed class AdressePosteHandler(IHttpContextAccessor accesseur) : DelegatingHandler
{
    public const string EnTete = "X-Forwarded-For";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Remove(EnTete);
        var adresse = accesseur.HttpContext?.Connection.RemoteIpAddress;
        if (adresse is not null)
        {
            if (adresse.IsIPv4MappedToIPv6) adresse = adresse.MapToIPv4();
            request.Headers.TryAddWithoutValidation(EnTete, adresse.ToString());
        }
        return base.SendAsync(request, cancellationToken);
    }
}
