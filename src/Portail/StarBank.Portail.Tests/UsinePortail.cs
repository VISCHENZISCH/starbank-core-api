using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Portail.Bff;
using StarBank.Portail.Demo;
using StarBank.Portail.Donnees;

namespace StarBank.Portail.Tests;

/// <summary>Le vrai portail, sur ses données de démonstration en mémoire, avec une horloge que le test avance.</summary>
public class UsinePortail : WebApplicationFactory<Program>
{
    public const string MotDePasse = "étoile du matin 42";

    public Horloge Horloge { get; } = new();
    public string Environnement { get; init; } = "Testing";
    public Dictionary<string, string?> Configuration { get; } = new() { ["Portail:Demo"] = "true", ["Portail:EssaisParMinute"] = "1000" };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environnement);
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
        var db = portee.ServiceProvider.GetRequiredService<PortailDbContext>();
        await action(db, portee.ServiceProvider);
        await db.SaveChangesAsync();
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
