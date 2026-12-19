using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>
/// Ajoute le jeton JWT de l'employé connecté (rangé, chiffré, dans le ticket du cookie)
/// à chaque appel vers l'API Core. Le navigateur ne voit jamais ce jeton.
/// Si l'API refuse ce jeton (401 avec un défi « Bearer » : session fermée, révoquée ou expirée), lève
/// <see cref="JetonRefuseException"/> pour que l'employé soit déconnecté. Un 401 sans défi Bearer (ancien mot de passe
/// faux, identifiants refusés) reste une réponse ordinaire.
/// </summary>
public sealed class JetonApiHandler(IHttpContextAccessor accesseur) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var jetonAjoute = false;
        var contexte = accesseur.HttpContext;
        if (contexte?.User.Identity?.IsAuthenticated == true && request.Headers.Authorization is null)
        {
            var jeton = await contexte.GetTokenAsync(Revendications.NomJeton);
            if (!string.IsNullOrEmpty(jeton))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jeton);
                jetonAjoute = true;
            }
        }

        var reponse = await base.SendAsync(request, cancellationToken);
        if (jetonAjoute && EstJetonRefuse(reponse))
        {
            reponse.Dispose();
            throw new JetonRefuseException($"L'API Core a refusé le jeton de l'employé ({request.Method} {request.RequestUri?.AbsolutePath}).");
        }
        return reponse;
    }

    /// <summary>401 accompagné du défi Bearer de JwtBearer : c'est le jeton lui-même qui est refusé.</summary>
    public static bool EstJetonRefuse(HttpResponseMessage reponse) =>
        reponse.StatusCode == HttpStatusCode.Unauthorized
        && reponse.Headers.WwwAuthenticate.Any(d => string.Equals(d.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase));
}
