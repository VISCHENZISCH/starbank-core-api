using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Commun.ApiCore.Auth;

/// <summary>
/// Déconnexion de l'employé : la session est d'abord fermée dans l'API Core (le jeton ne sert plus à rien), puis le cookie
/// du back-office est effacé. Si l'API ne répond pas, la déconnexion locale a lieu quand même et l'incident est journalisé
/// (le jeton reste alors valable jusqu'à son expiration : l'administrateur peut fermer la session).
/// </summary>
public static class DeconnexionEmploye
{
    public static async Task DeconnecterAsync(HttpContext contexte, IDeconnexionApi api, ILogger journal)
    {
        try
        {
            await api.DeconnecterAsync(contexte.RequestAborted);
        }
        catch (JetonRefuseException)
        {
            // Session déjà fermée ou expirée côté API : rien à fermer.
        }
        catch (ApiCoreException e)
        {
            journal.LogWarning(e, "Session de {Login} non fermée dans l'API Core (statut {Statut}), incident {Reference} : déconnexion locale seulement",
                contexte.User.Identity?.Name, e.CodeAffiche, Format.ReferenceIncident());
        }
        await contexte.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
