using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>
/// Ajoute le jeton JWT de l'employé connecté (rangé, chiffré, dans le ticket du cookie)
/// à chaque appel vers l'API Core. Le navigateur ne voit jamais ce jeton.
/// </summary>
public sealed class JetonApiHandler(IHttpContextAccessor accesseur) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var contexte = accesseur.HttpContext;
        if (contexte?.User.Identity?.IsAuthenticated == true && request.Headers.Authorization is null)
        {
            var jeton = await contexte.GetTokenAsync(Revendications.NomJeton);
            if (!string.IsNullOrEmpty(jeton))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jeton);
        }
        return await base.SendAsync(request, cancellationToken);
    }
}
