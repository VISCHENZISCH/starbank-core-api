using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace StarBank.Portail.Identite;

/// <summary>Relie le cookie à une session en base, à chaque requête. Répond 401 ou 403, sans redirection : le site gère l'affichage.</summary>
public class AuthentificationClient(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory journal, UrlEncoder encodeur, ServiceSessions sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, journal, encodeur)
{
    public const string Schema = "SessionClient";
    private const string Etape = "etape";

    /// <summary>Connexion terminée, double authentification comprise.</summary>
    public const string PolitiqueOuverte = "SessionOuverte";
    /// <summary>Mot de passe accepté, second facteur à installer ou à saisir.</summary>
    public const string PolitiqueEnCours = "ConnexionEnCours";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (await sessions.TrouverAsync(Context, Context.RequestAborted) is not { } session) return AuthenticateResult.NoResult();
        Context.Features.Set(session);
        var identite = new ClaimsIdentity([new Claim(Etape, session.Etape.ToString())], Schema);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identite), Schema));
    }

    public static void Enregistrer(IServiceCollection services)
    {
        services.AddAuthentication(Schema).AddScheme<AuthenticationSchemeOptions, AuthentificationClient>(Schema, null);
        services.AddAuthorizationBuilder()
            .AddPolicy(PolitiqueOuverte, p => p.RequireClaim(Etape, nameof(EtapeSession.Ouverte)))
            .AddPolicy(PolitiqueEnCours, p => p.RequireClaim(Etape, nameof(EtapeSession.Enrolement), nameof(EtapeSession.SecondFacteur)))
            // Une route sans politique déclarée est fermée, pas ouverte.
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireClaim(Etape, nameof(EtapeSession.Ouverte)).Build());
    }
}
