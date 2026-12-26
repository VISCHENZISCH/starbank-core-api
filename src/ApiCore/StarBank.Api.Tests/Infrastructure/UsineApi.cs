using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.Api.Controle;
using StarBank.Api.Courriels;
using StarBank.Api.Portail;
using StarBank.Api.Tests.Auth;
using StarBank.Application.Abstractions;
using StarBank.Application.Auth;
using StarBank.Infrastructure.Securite;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Persistence;
using StarBank.Infrastructure.Portail;

namespace StarBank.Api.Tests.Infrastructure;

/// <summary>
/// API Core de test : base EF en mémoire propre à chaque usine (pas de PostgreSQL ni de Docker sur le poste),
/// clé JWT de test, pas d'amorçage d'administrateur. Les index uniques et les valeurs SQL par défaut
/// ne sont pas appliqués par ce fournisseur : les services doivent vérifier eux-mêmes les doublons.
/// </summary>
public class UsineApi : WebApplicationFactory<Program>
{
    public const string MotDePasse = "Mot-de-passe-de-test-2026";

    /// <summary>Clé HMAC des exports du journal d'audit dans les tests.</summary>
    public static readonly byte[] CleEmpreinteAudit = Enumerable.Range(141, 32).Select(i => (byte)i).ToArray();

    /// <summary>Clé des codes d'activation, partagée avec le portail.</summary>
    public static readonly byte[] CleCodesPortail = Enumerable.Range(181, 32).Select(i => (byte)i).ToArray();

    private readonly string _base = "starbank-tests-" + Guid.NewGuid();

    /// <summary>Horloge figée de l'API (jetons, défis, codes du second facteur) : n'avance que sur demande des tests.</summary>
    public HorlogeDeTest Horloge { get; } = new();

    /// <summary>Configuration supplémentaire propre à un test.</summary>
    public Dictionary<string, string?> Configuration { get; } = new();

    /// <summary>Services supplémentaires propres à un test (par ex. un filtre de démarrage qui fixe l'adresse distante).</summary>
    public Action<IServiceCollection>? ServicesSupplementaires { get; set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        var reglages = new Dictionary<string, string?>
        {
            ["ConnectionStrings:StarBank"] = "Host=inutilise",
            ["Jwt:Cle"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("cle-de-test-starbank-api-32-octets-minimum!")),
            ["SecondFacteur:Cle"] = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()),
            ["Pieces:Cle"] = Convert.ToBase64String(Enumerable.Range(101, 32).Select(i => (byte)i).ToArray()),
            ["Audit:CleEmpreinte"] = Convert.ToBase64String(CleEmpreinteAudit),
            ["BackOffice:Adresse"] = "https://back-office.test/",
            ["Courriel:Simulation"] = "true",
            ["ConnectionStrings:Portail"] = "Host=inutilise",
            ["Portail:CleCodes"] = Convert.ToBase64String(CleCodesPortail),
            ["Logging:LogLevel:Default"] = "Warning",
        };
        foreach (var (cle, valeur) in Configuration) reglages[cle] = valeur;
        foreach (var (cle, valeur) in reglages) builder.UseSetting(cle, valeur);

        builder.ConfigureServices(services =>
        {
            ConfigurerBase(services);
            // Pas de tâche de fond : un test vide lui-même la file des e-mails ou lance le contrôle, au moment qu'il choisit.
            foreach (var tache in new[] { typeof(EnvoiCourrielsEnFond), typeof(ControleEnFond), typeof(CoreSyncEnFond) })
                if (services.SingleOrDefault(d => d.ImplementationType == tache) is { } service) services.Remove(service);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Horloge);
            // Jetons d'accès validés avec la même horloge que celle qui les émet : un test qui avance l'horloge
            // (pas TOTP épuisé, défi expiré) ne produit pas un jeton « pas encore valable » pour l'heure système.
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
                o.TokenValidationParameters.LifetimeValidator = (debut, fin, _, p) =>
                {
                    var maintenant = Horloge.GetUtcNow().UtcDateTime;
                    return fin is not null && maintenant < fin.Value + p.ClockSkew
                        && (debut is null || maintenant >= debut.Value - p.ClockSkew);
                });
            ServicesSupplementaires?.Invoke(services);
        });
    }

    /// <summary>Remplace PostgreSQL par la base en mémoire ; <c>UsinePostgres</c> garde la vraie base.</summary>
    protected virtual void ConfigurerBase(IServiceCollection services)
    {
        services.RemoveAll<DbContextOptions<StarBankDbContext>>();
        services.RemoveAll<DbContextOptions>();
        services.RemoveAll(typeof(IDbContextOptionsConfiguration<StarBankDbContext>));
        services.AddDbContext<StarBankDbContext>(o => o.UseInMemoryDatabase(_base));
        if (services.All(d => d.ServiceType != typeof(PortailDbContext))) return; // espace client non relié
        services.RemoveAll<DbContextOptions<PortailDbContext>>();
        services.RemoveAll(typeof(IDbContextOptionsConfiguration<PortailDbContext>));
        services.AddDbContext<PortailDbContext>(o => o.UseInMemoryDatabase(_base + "-portail"));
    }

    /// <summary>Ajoute un employé actif avec <see cref="MotDePasse"/>.</summary>
    public async Task<Employe> AjouterEmployeAsync(string login, Role role, Action<Employe>? reglage = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StarBankDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IMotDePasseHasher>();
        var employe = new Employe
        {
            Matricule = "M-" + login,
            Nom = "Employé " + login,
            Login = login,
            MotDePasseHash = hasher.Hasher(MotDePasse),
            Role = role,
        };
        reglage?.Invoke(employe);
        db.Employes.Add(employe);
        await db.SaveChangesAsync();
        return employe;
    }

    /// <summary>Lit ou modifie la base de test hors requête HTTP.</summary>
    public async Task<T> BaseAsync<T>(Func<StarBankDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<StarBankDbContext>());
    }

    /// <summary>Client HTTP qui accepte le XML, avec un jeton Bearer si fourni.</summary>
    public HttpClient ClientXml(string? jeton = null)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));
        if (jeton is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jeton);
        return client;
    }

    public static StringContent Xml(string corps) => new(corps, Encoding.UTF8, "application/xml");

    public static async Task<XElement> LireXmlAsync(HttpResponseMessage reponse) =>
        XElement.Parse(await reponse.Content.ReadAsStringAsync());

    /// <summary>Valeur d'un élément enfant, quel que soit son espace de noms (ProblemDetails est dans urn:ietf:rfc:7807).</summary>
    public static string? Valeur(XElement racine, string nom) =>
        racine.Descendants().FirstOrDefault(e => e.Name.LocalName == nom)?.Value;

    /// <summary>
    /// Connexion complète d'un employé : mot de passe, puis second facteur (enrôlement la première fois).
    /// Choisit un pas de temps jamais utilisé (anti-rejeu) ; l'horloge n'avance que si la fenêtre est épuisée.
    /// </summary>
    public async Task<string> ConnexionCompleteAsync(string login)
    {
        var r = await ClientXml().PostAsync("api/auth/connexion",
            Xml($"<Connexion><Login>{login}</Login><MotDePasse>{MotDePasse}</MotDePasse></Connexion>"));
        r.EnsureSuccessStatusCode();
        var defi = await LireXmlAsync(r);
        var code = await CodeValideAsync(login);
        var r2 = await ClientXml().PostAsync("api/auth/second-facteur",
            Xml($"<SecondFacteur><Defi>{Valeur(defi, "Jeton")}</Defi><Code>{code}</Code></SecondFacteur>"));
        r2.EnsureSuccessStatusCode();
        return Valeur(await LireXmlAsync(r2), "Jeton")!;
    }

    /// <summary>Code TOTP acceptable maintenant pour l'employé (secret lu et déchiffré en base, hors HTTP).</summary>
    public async Task<string> CodeValideAsync(string login)
    {
        for (var tentative = 0; ; tentative++)
        {
            await using var scope = Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<StarBankDbContext>();
            var employe = await db.Employes.AsNoTracking().FirstAsync(e => e.Login == login);
            var secret = scope.ServiceProvider.GetRequiredService<ISecondFacteurService>().Dechiffrer(employe.SecondFacteurSecret!)!;
            var courant = Totp.Pas(Horloge.GetUtcNow());
            for (var pas = courant - 1; pas <= courant + 1; pas++)
                if (employe.SecondFacteurDernierPas is null || pas > employe.SecondFacteurDernierPas)
                    return Totp.Code(secret, pas);
            Horloge.Avancer(TimeSpan.FromSeconds(Totp.PasSecondes));
        }
    }
}
