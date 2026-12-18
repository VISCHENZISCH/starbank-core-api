using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Tests.Infrastructure;

/// <summary>
/// Hôte de test : tous les clients de l'API Core en mode factice, et une authentification de test
/// activée par l'en-tête X-Test-Role (sans en-tête : le vrai cookie, donc redirection vers /Connexion).
/// </summary>
public class UsineBackOffice : WebApplicationFactory<Program>
{
    public const string EnTeteRole = "X-Test-Role";
    public const string SchemaTest = "Test";
    public const string MotDePasseDemo = "mot-de-passe-de-test-123";
    public const string CodeDemo = "470213";

    /// <summary>Configuration supplémentaire propre à un test.</summary>
    public Dictionary<string, string?> Configuration { get; } = new();

    /// <summary>Remplacements de services propres à un test (fakes instrumentés, etc.).</summary>
    public List<Action<IServiceCollection>> Remplacements { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting et non ConfigureAppConfiguration : Program.cs lit la configuration
        // (clients factices, modules) avant que l'usine n'ajoute ses propres sources.
        var reglages = new Dictionary<string, string?>
        {
            ["ApiCore:BaseUrl"] = "https://api-core.test/",
            ["ApiCore:Factices:Clients"] = "true",
            ["ApiCore:Factices:Comptes"] = "true",
            ["ApiCore:Factices:TableauDeBord"] = "true",
            ["ApiCore:Factices:SecondFacteur"] = "true",
            ["ApiCore:Factices:VerificationMotDePasse"] = "true",
            ["ApiCore:Factices:TransactionsEnAttente"] = "true",
            ["ApiCore:Factices:Auth"] = "true",
            ["ApiCore:Factices:DecisionsTransactions"] = "true",
            ["ApiCore:Factices:Guichet"] = "true",
            ["ApiCore:Factices:Rapprochements"] = "true",
            ["ApiCore:Factices:RH"] = "true",
            ["ApiCore:Factices:Administration"] = "true",
            ["ApiCore:Demo:MotDePasse"] = MotDePasseDemo,
            ["ApiCore:Demo:CodeSecondFacteur"] = CodeDemo,
            // TestServer ne fournit pas d'adresse IP distante : le contrôle réseau est testé à part.
            ["BackOffice:Postes:ExigerReseauInterne"] = "false",
            ["BackOffice:Postes:ReseauxInternes:0"] = "127.0.0.1/32",
            ["Serilog:MinimumLevel:Default"] = "Warning",
            // Les tests d'une même classe partagent l'adresse du client : la limite est testée à part.
            ["BackOffice:Connexion:TentativesParMinute"] = "1000",
        };
        foreach (var (cle, valeur) in Configuration) reglages[cle] = valeur;
        foreach (var (cle, valeur) in reglages) builder.UseSetting(cle, valeur);

        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication()
                .AddScheme<AuthenticationSchemeOptions, AuthentificationTest>(SchemaTest, null)
                .AddPolicyScheme("TestOuCookie", null, o => o.ForwardDefaultSelector = ctx =>
                    ctx.Request.Headers.ContainsKey(EnTeteRole) ? SchemaTest : CookieAuthenticationDefaults.AuthenticationScheme);
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = "TestOuCookie";
                o.DefaultAuthenticateScheme = "TestOuCookie";
                o.DefaultChallengeScheme = "TestOuCookie";
                o.DefaultForbidScheme = "TestOuCookie";
            });
            foreach (var r in Remplacements) r(services);
        });
    }

    /// <summary>Client HTTPS (cookies Secure) qui ne suit pas les redirections.</summary>
    public HttpClient Client(string? role = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        if (role is not null) client.DefaultRequestHeaders.Add(EnTeteRole, role);
        return client;
    }
}

/// <summary>Employé fictif dont le rôle vient de l'en-tête X-Test-Role.</summary>
public sealed class AuthentificationTest(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public static readonly Guid EmployeId = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000002");

    /// <summary>Identifiant de connexion de l'employé fictif, selon son rôle (comptes de FakeAuthApi).</summary>
    public static string Login(string role) => role switch
    {
        RolesApi.Comptable => "compta.01",
        RolesApi.Guichetier => "guichet.01",
        RolesApi.RH => "rh.01",
        RolesApi.Administrateur => "admin",
        _ => "conseiller.02"
    };

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UsineBackOffice.EnTeteRole, out var role))
            return Task.FromResult(AuthenticateResult.NoResult());

        var identite = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, EmployeId.ToString()),
            new Claim(ClaimTypes.Name, Login(role.ToString())),
            new Claim(Revendications.NomComplet, role.ToString() switch
            {
                RolesApi.Comptable => "M. Kpossou",
                RolesApi.Guichetier => "S. Adjovi",
                RolesApi.RH => "F. Dossa",
                RolesApi.Administrateur => "Administrateur",
                _ => "Adjoa Hounkpè"
            }),
            new Claim(ClaimTypes.Role, role.ToString()),
            new Claim(Revendications.Poste, "poste-test-01"),
        ], UsineBackOffice.SchemaTest);
        var proprietes = new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(6).AddMinutes(12) };
        proprietes.StoreTokens([new AuthenticationToken { Name = Revendications.NomJeton, Value = "jeton-de-test" }]);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identite), proprietes, UsineBackOffice.SchemaTest)));
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.Redirect("/AccesRefuse");
        return Task.CompletedTask;
    }
}
