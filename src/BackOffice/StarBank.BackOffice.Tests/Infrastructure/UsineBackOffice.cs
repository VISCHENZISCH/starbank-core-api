using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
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

    /// <summary>Configuration supplémentaire propre à un test.</summary>
    public Dictionary<string, string?> Configuration { get; } = new();

    /// <summary>Remplacements de services propres à un test (fakes instrumentés, etc.).</summary>
    public List<Action<IServiceCollection>> Services { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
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
            ["BackOffice:Postes:ReseauxInternes:0"] = "127.0.0.1/32",
            ["Serilog:MinimumLevel:Default"] = "Warning",
        }).AddInMemoryCollection(Configuration));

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
            foreach (var s in Services) s(services);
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

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UsineBackOffice.EnTeteRole, out var role))
            return Task.FromResult(AuthenticateResult.NoResult());

        var identite = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, EmployeId.ToString()),
            new Claim(ClaimTypes.Name, role.ToString() == RolesApi.Comptable ? "compta.01" : "conseiller.02"),
            new Claim(Revendications.NomComplet, role.ToString() == RolesApi.Comptable ? "M. Kpossou" : "Adjoa Hounkpè"),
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
