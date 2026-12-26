using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Portail.Bff;
using StarBank.Portail.Demo;
using StarBank.Portail.Donnees;
using StarBank.Portail.Identite;

namespace StarBank.Portail.Tests;

/// <summary>
/// Le vrai portail, avec une horloge que le test avance. Données de démonstration en mémoire ; si STARBANK_TEST_POSTGRES désigne un
/// serveur jetable, les mêmes clients sont sur PostgreSQL et le portail est réglé comme sur le serveur : démonstration coupée,
/// migrations, rôle portail_app (deploy/starlab/db-portail-roles.sql).
/// </summary>
public class UsinePortail : WebApplicationFactory<Program>
{
    public const string MotDePasse = "étoile du matin 42";

    private const string MotDePasseRole = "jetable";
    private static readonly string? Serveur = Environment.GetEnvironmentVariable("STARBANK_TEST_POSTGRES") is { Length: > 0 } v ? v : null;
    private static readonly SemaphoreSlim Roles = new(1, 1);

    private readonly string _base = "starbank_portail_essai_" + Guid.NewGuid().ToString("N");
    private DirectoryInfo? _cles;

    /// <summary>Vrai pour les tests qui portent sur la démonstration elle-même.</summary>
    public bool EnMemoire { get; init; }

    private bool SurPostgres => Serveur is not null && !EnMemoire;

    public Horloge Horloge { get; } = new();
    public string Environnement { get; init; } = "Testing";
    public Dictionary<string, string?> Configuration { get; } = new() { ["Portail:Demo"] = "true", ["Portail:EssaisParMinute"] = "1000" };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environnement);
        if (SurPostgres) PreparerBaseAsync().GetAwaiter().GetResult();
        foreach (var (cle, valeur) in Configuration) builder.UseSetting(cle, valeur);
        builder.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(Horloge));
    }

    /// <summary>Navigateur du site : garde les cookies et envoie l'en-tête du portail.</summary>
    public HttpClient Navigateur(bool enTete = true)
    {
        var c = CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        if (enTete) c.DefaultRequestHeaders.Add(Protections.EnTete, "1");
        return c;
    }

    public async Task DansLaBaseAsync(Func<PortailDbContext, IServiceProvider, Task> action)
    {
        using var portee = Services.CreateScope();
        // Sur PostgreSQL, le test joue le rôle de la banque : le portail n'a pas le droit d'écrire dans la copie des comptes.
        await using var proprietaire = SurPostgres ? Contexte("portail_proprietaire") : null;
        var db = proprietaire ?? portee.ServiceProvider.GetRequiredService<PortailDbContext>();
        await action(db, portee.ServiceProvider);
        await db.SaveChangesAsync();
    }

    private string Connexion(string? role = null)
    {
        var c = new NpgsqlConnectionStringBuilder(Serveur) { Database = _base, Pooling = false };
        if (role is not null) (c.Username, c.Password) = (role, MotDePasseRole);
        return c.ConnectionString;
    }

    private PortailDbContext Contexte(string role) => new(new DbContextOptionsBuilder<PortailDbContext>().UseNpgsql(Connexion(role)).Options);

    private static async Task ExecuterAsync(string connexion, string sql)
    {
        await using var c = new NpgsqlConnection(connexion);
        await c.OpenAsync();
        await using var commande = new NpgsqlCommand(sql, c);
        await commande.ExecuteNonQueryAsync();
    }

    /// <summary>Base neuve avec les rôles et les migrations du serveur, semée des clients de démonstration.</summary>
    private async Task PreparerBaseAsync()
    {
        await ExecuterAsync(Serveur!, $"CREATE DATABASE {_base}");
        using var lecteur = new StreamReader(typeof(UsinePortail).Assembly.GetManifestResourceStream("db-portail-roles.sql")!);
        var script = (await lecteur.ReadToEndAsync()).Replace("DATABASE starbank_portail ", $"DATABASE {_base} ");

        // Les rôles sont communs à tout le serveur : créés par le premier qui passe.
        await Roles.WaitAsync();
        try
        {
            await using var c = new NpgsqlConnection(Serveur);
            await c.OpenAsync();
            await using var existe = new NpgsqlCommand("SELECT 1 FROM pg_roles WHERE rolname = 'portail_app'", c);
            if (await existe.ExecuteScalarAsync() is not null)
                script = string.Join('\n', script.Split('\n').Where(l => !l.StartsWith("CREATE ROLE ", StringComparison.Ordinal)));
            await ExecuterAsync(Connexion(), script);
            foreach (var role in new[] { "portail_proprietaire", "portail_app" })
                await ExecuterAsync(Connexion(), $"ALTER ROLE {role} PASSWORD '{MotDePasseRole}'");
        }
        finally { Roles.Release(); }

        var cle = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        await using (var db = Contexte("portail_proprietaire"))
        {
            await db.Database.MigrateAsync();
            await DonneesDemo.SemerAsync(db, new EmpreinteCode(Options.Create(new PortailOptions { CleCodes = cle })), Horloge.GetUtcNow().UtcDateTime);
        }
        _cles = Directory.CreateTempSubdirectory("starbank-portail-cles-");
        Configuration["Portail:Demo"] = "false";
        Configuration["Portail:CleCodes"] = cle;
        Configuration["Portail:DossierCles"] = _cles.FullName;
        Configuration["ConnectionStrings:Portail"] = Connexion("portail_app");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (SurPostgres && _cles is not null)
        {
            await ExecuterAsync(Serveur!, $"DROP DATABASE IF EXISTS {_base} WITH (FORCE)");
            _cles.Delete(recursive: true);
            _cles = null;
        }
        GC.SuppressFinalize(this);
    }

    /// <summary>Active le client et termine sa connexion ; renvoie la clé de son application d'authentification.</summary>
    public async Task<string> ActiverAsync(HttpClient c, string client = DonneesDemo.Client)
    {
        var r = await c.PostAsJsonAsync("/bff/activation", new { numeroClient = client, code = DonneesDemo.Code, motDePasse = MotDePasse });
        r.EnsureSuccessStatusCode();
        var cle = (await (await c.PostAsync("/bff/second-facteur/installation", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cle").GetString()!;
        (await c.PostAsJsonAsync("/bff/second-facteur", new { code = Totp(cle) })).EnsureSuccessStatusCode();
        return cle;
    }

    /// <summary>Code de l'application d'authentification (RFC 6238), décalé d'un ou plusieurs pas de 30 secondes.</summary>
    public static string Totp(string cleBase32, int decalage = 0)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(cleBase32.Select(l => Convert.ToString(alphabet.IndexOf(l), 2).PadLeft(5, '0')));
        var cle = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var pas = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(pas, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30 + decalage);
        var h = HMACSHA1.HashData(cle, pas);
        var n = BinaryPrimitives.ReadInt32BigEndian(h.AsSpan(h[^1] & 0xf)) & 0x7fffffff;
        return (n % 1_000_000).ToString("D6");
    }
}

public class Horloge : TimeProvider
{
    private TimeSpan _avance;
    public void Avancer(TimeSpan duree) => _avance += duree;
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _avance;
}
