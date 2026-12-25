using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Cache;
using StarBank.BackOffice.Commun.Cache;
using StarBank.BackOffice.Exploitation;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Cache;

/// <summary>Test ignoré sans la variable STARBANK_TEST_REDIS (adresse d'un Redis jetable), posée seulement par GitHub Actions.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactRedisAttribute : FactAttribute
{
    public static string? Serveur => Environment.GetEnvironmentVariable("STARBANK_TEST_REDIS") is { Length: > 0 } v ? v : null;

    public FactRedisAttribute() => Skip = Serveur is null ? "Demande Redis (STARBANK_TEST_REDIS) : lancé par GitHub Actions." : null;
}

internal static class OutilsCache
{
    public static MagasinMemoire Memoire() => new(new MemoryCache(new MemoryCacheOptions()));

    public static CachePartage EnMemoire() => new(Memoire(), new EphemeralDataProtectionProvider());

    public static MagasinRedis Redis(string adresse) =>
        new(Options.Create(new RedisOptions { Adresse = adresse }), Memoire(), NullLogger<MagasinRedis>.Instance);
}

public class CacheTests
{
    private const string Absent = "127.0.0.1:1"; // aucun serveur n'écoute ici

    private sealed record Secret(string Jeton);

    /// <summary>Garde ce que Redis recevrait.</summary>
    private sealed class MagasinVisible : IMagasinCache
    {
        public Dictionary<string, byte[]> Contenu { get; } = [];
        public Task<byte[]?> LireAsync(string cle) => Task.FromResult(Contenu.GetValueOrDefault(cle));
        public Task EcrireAsync(string cle, byte[] valeur, TimeSpan duree) { Contenu[cle] = valeur; return Task.CompletedTask; }
        public Task RetirerAsync(string cle) { Contenu.Remove(cle); return Task.CompletedTask; }
        public Task<long> CompterAsync(string cle, TimeSpan duree) => Task.FromResult(1L);
    }

    [Fact]
    public async Task Redis_ne_voit_ni_le_jeton_ni_l_identifiant_du_cookie()
    {
        var magasin = new MagasinVisible();
        var cache = new CachePartage(magasin, new EphemeralDataProtectionProvider());

        await cache.EcrireAsync("connexion", "identifiant-du-cookie", new Secret("jeton-secret"), TimeSpan.FromMinutes(5));

        var (cle, valeur) = Assert.Single(magasin.Contenu);
        Assert.StartsWith("starbank:connexion:", cle);
        Assert.DoesNotContain("identifiant-du-cookie", cle);
        Assert.DoesNotContain("jeton-secret", Encoding.UTF8.GetString(valeur));
        Assert.Equal("jeton-secret", (await cache.LireAsync<Secret>("connexion", "identifiant-du-cookie"))!.Jeton);
    }

    [Fact]
    public async Task Une_valeur_modifiee_ou_deplacee_dans_Redis_compte_comme_absente()
    {
        var magasin = new MagasinVisible();
        var cache = new CachePartage(magasin, new EphemeralDataProtectionProvider());
        await cache.EcrireAsync("connexion", "a", new Secret("a"), TimeSpan.FromMinutes(5));
        await cache.EcrireAsync("connexion", "b", new Secret("b"), TimeSpan.FromMinutes(5));
        var cles = magasin.Contenu.Keys.ToArray();

        magasin.Contenu[cles[0]] = magasin.Contenu[cles[1]]; // la valeur de b, à la place de a
        Assert.Null(await cache.LireAsync<Secret>("connexion", "a"));
        Assert.DoesNotContain(cles[0], magasin.Contenu.Keys);

        magasin.Contenu[cles[1]] = [1, 2, 3];
        Assert.Null(await cache.LireAsync<Secret>("connexion", "b"));
    }

    [Fact]
    public async Task Redis_absent_la_memoire_prend_le_relais_sans_faire_attendre()
    {
        await using var redis = OutilsCache.Redis(Absent);
        await redis.EcrireAsync("k", [7], TimeSpan.FromMinutes(1)); // le premier appel tente la liaison

        var chrono = Stopwatch.StartNew();
        Assert.Equal([7], await redis.LireAsync("k"));
        Assert.Equal(1, await redis.CompterAsync("n", TimeSpan.FromMinutes(1)));
        Assert.Equal(2, await redis.CompterAsync("n", TimeSpan.FromMinutes(1)));
        await redis.RetirerAsync("k");
        Assert.Null(await redis.LireAsync("k"));
        Assert.False(await redis.RepondAsync());
        Assert.True(chrono.Elapsed < TimeSpan.FromSeconds(3), $"{chrono.Elapsed}");
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("127.0.0.1:6379", true)]
    [InlineData("localhost:6379", true)]
    [InlineData("10.10.30.40:6379", false)]
    [InlineData("redis:6379", false)]
    public void L_adresse_de_Redis_doit_etre_locale_car_la_liaison_n_est_pas_chiffree(string adresse, bool acceptee) =>
        Assert.Equal(acceptee, new RedisOptions { Adresse = adresse }.Locale());

    [Theory]
    [InlineData(null, HttpStatusCode.ServiceUnavailable)]
    [InlineData(Absent, HttpStatusCode.ServiceUnavailable)]
    public async Task La_sonde_dit_que_Redis_manque_mais_le_back_office_reste_sain(string? adresse, HttpStatusCode attendu)
    {
        await using var usine = new UsineBackOffice();
        if (adresse is not null) usine.Configuration["Redis:Adresse"] = adresse;
        var client = usine.Client();

        Assert.Equal(attendu, (await client.GetAsync(MiseEnService.SanteCache)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(MiseEnService.Sante)).StatusCode);
        Assert.Equal(adresse is not null, usine.Services.GetRequiredService<IMagasinCache>() is MagasinRedis);
    }

    // ---------- Vrai Redis (GitHub Actions) ----------

    [FactRedis]
    public async Task Deux_back_offices_partagent_les_memes_donnees()
    {
        await using var un = OutilsCache.Redis(FactRedisAttribute.Serveur!);
        await using var deux = OutilsCache.Redis(FactRedisAttribute.Serveur!);
        var cle = "test:" + Guid.NewGuid();

        await un.EcrireAsync(cle, [1, 2, 3], TimeSpan.FromSeconds(1));
        Assert.Equal([1, 2, 3], await deux.LireAsync(cle));
        await Task.Delay(1300);
        Assert.Null(await deux.LireAsync(cle));

        await un.EcrireAsync(cle, [4], TimeSpan.FromMinutes(1));
        await deux.RetirerAsync(cle);
        Assert.Null(await un.LireAsync(cle));
        Assert.True(await un.RepondAsync());
    }

    [FactRedis]
    public async Task Les_essais_simultanes_sont_tous_comptes()
    {
        await using var un = OutilsCache.Redis(FactRedisAttribute.Serveur!);
        await using var deux = OutilsCache.Redis(FactRedisAttribute.Serveur!);
        var cle = "test:" + Guid.NewGuid();

        var totaux = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => (i % 2 == 0 ? un : deux).CompterAsync(cle, TimeSpan.FromSeconds(1))));

        Assert.Equal(Enumerable.Range(1, 50).Select(n => (long)n), totaux.Order());
        await Task.Delay(1300);
        Assert.Equal(1, await un.CompterAsync(cle, TimeSpan.FromSeconds(1)));
    }
}
