using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Administration;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Tests.Administration;

/// <summary>Connexions des sept derniers jours : par jour de l'agence, et par identifiant refusé.</summary>
public class ConnexionsTests
{
    private const string Url = "api/admin/securite/connexions";
    private const string Connexion = "POST api/auth/connexion";
    private const string SecondFacteur = "POST api/auth/second-facteur";

    private static JournalAudit Ligne(DateTime le, string resultat, string? login, string action = Connexion) => new()
    {
        Horodatage = le, Action = action, Resultat = resultat, AdresseIp = "10.10.30.31",
        Ressource = "/" + action[5..] + (login is null ? "" : $" (login={login})")
    };

    private static Task AjouterAsync(UsineApi usine, params JournalAudit[] lignes) =>
        usine.BaseAsync(db => { db.JournauxAudit.AddRange(lignes); return db.SaveChangesAsync(); });

    private static async Task<XElement> LireAsync(HttpClient client)
    {
        var r = await client.GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await UsineApi.LireXmlAsync(r);
    }

    private static (int, int, int) Chiffres(XElement jour) =>
        ((int)jour.Element("Reussies")!, (int)jour.Element("Refusees")!, (int)jour.Element("Bloquees")!);

    /// <summary>Vrais parcours : mot de passe faux, code faux, compte verrouillé. Le mot de passe seul n'est pas une connexion.</summary>
    [Fact]
    public async Task Les_deux_etapes_de_la_connexion_sont_comptees()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var admin = usine.ClientXml(await usine.ConnexionCompleteAsync("admin.01"));
        async Task<HttpResponseMessage> EntrerAsync(string motDePasse) => await usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml($"<Connexion><Login>guichet.01</Login><MotDePasse>{motDePasse}</MotDePasse></Connexion>"));

        var defi = UsineApi.Valeur(await UsineApi.LireXmlAsync(await EntrerAsync(UsineApi.MotDePasse)), "Jeton");
        var code = await usine.CodeValideAsync("guichet.01");
        var faux = code == "000000" ? "000001" : "000000";
        var refus = await usine.ClientXml().PostAsync("api/auth/second-facteur", UsineApi.Xml($"<SecondFacteur><Defi>{defi}</Defi><Code>{faux}</Code></SecondFacteur>"));
        Assert.Equal(HttpStatusCode.Unauthorized, refus.StatusCode);
        for (var i = 0; i < 6; i++) await EntrerAsync("mauvais-mot-de-passe"); // les derniers : compte verrouillé, 403

        var xml = await LireAsync(admin);
        Assert.Equal((1, 7, 0), Chiffres(xml.Descendants("Jour").Last()));
        var vise = Assert.Single(xml.Descendants("Compte"));
        Assert.Equal(("guichet.01", "true", "7"), (UsineApi.Valeur(vise, "Login"), UsineApi.Valeur(vise, "LoginExistant"), UsineApi.Valeur(vise, "Refus")));
    }

    [Fact]
    public async Task Sept_jours_de_l_agence_meme_sans_connexion()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var admin = usine.ClientXml(await usine.ConnexionCompleteAsync("admin.01"));
        var aujourdhui = Agence.Jour(usine.Horloge.GetUtcNow().UtcDateTime);
        // Minuit de l'agence, en UTC : 23 h la veille.
        var minuit = DateTime.SpecifyKind(aujourdhui.ToDateTime(TimeOnly.MinValue) - Agence.DecalageUtc, DateTimeKind.Utc);
        await AjouterAsync(usine,
            Ligne(minuit.AddMinutes(-1), "401", "inconnu"), // hier, 23 h 59
            Ligne(minuit, "429", null), // aujourd'hui, 0 h 00
            Ligne(minuit.AddDays(-6), "200", "rh.01", SecondFacteur), // premier instant de la période
            Ligne(minuit.AddDays(-6).AddMinutes(-1), "401", "trop.vieux"),
            Ligne(minuit.AddDays(-2), "200", "rh.01")); // mot de passe seul

        var xml = await LireAsync(admin);
        var jours = xml.Descendants("Jour").ToList();
        Assert.Equal(Enumerable.Range(-6, 7).Select(i => aujourdhui.AddDays(i).ToString("yyyy-MM-dd")), jours.Select(j => UsineApi.Valeur(j, "Date")));
        Assert.Equal([(1, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 1, 0), (1, 1, 1)], jours.Select(Chiffres));
        var vise = Assert.Single(xml.Descendants("Compte"));
        Assert.Equal(("inconnu", "false"), (UsineApi.Valeur(vise, "Login"), UsineApi.Valeur(vise, "LoginExistant")));
    }

    [Theory]
    [InlineData(Role.Guichetier)]
    [InlineData(Role.Comptable)]
    [InlineData(Role.RH)]
    public async Task Reserve_a_l_administrateur(Role role)
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("autre.01", role);
        var client = usine.ClientXml(await usine.ConnexionCompleteAsync("autre.01"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Url)).StatusCode);
    }

    /// <summary>La base en mémoire accepte des requêtes que PostgreSQL refuserait : on vérifie que celle-ci se traduit, sans base.</summary>
    [Fact]
    public void Le_regroupement_par_jour_se_traduit_pour_postgresql()
    {
        using var db = new StarBankDbContext(new DbContextOptionsBuilder<StarBankDbContext>().UseNpgsql("Host=inutilise").Options);
        var sql = AdministrationService.ConnexionsParJour(db, DateTime.UtcNow).ToQueryString();
        Assert.Contains("GROUP BY", sql);
        Assert.Contains("date_trunc('day'", sql);
    }

    [FactPostgres]
    public async Task Le_regroupement_par_jour_est_juste_sur_postgresql()
    {
        await using var usine = await UsinePostgres.CreerAsync();
        var minuit = new DateTime(2026, 12, 23, 23, 0, 0, DateTimeKind.Utc); // 24 décembre, 0 h à l'agence
        await AjouterAsync(usine, Ligne(minuit.AddMinutes(-1), "401", "a"), Ligne(minuit, "401", "a"), Ligne(minuit.AddHours(5), "401", "b"));
        var lus = await usine.BaseAsync(db => AdministrationService.ConnexionsParJour(db, minuit.AddDays(-1)).OrderBy(c => c.Jour).ToListAsync());
        Assert.Equal([(23, 1), (24, 2)], lus.Select(c => (c.Jour.Day, c.Nombre)));
    }
}
