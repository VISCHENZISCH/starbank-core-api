using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Infrastructure;

namespace StarBank.Api.Tests.Reseau;

public class AdressePosteTests
{
    private const string Serveur = "10.10.30.5";
    private const string ProxyEnTete = "X-Test-Remote";

    /// <summary>Fixe Connection.RemoteIpAddress (TestServer n'en fournit pas) avant tout le reste du pipeline.</summary>
    private sealed class FixeAdresseDistante : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, suite) =>
            {
                if (ctx.Request.Headers.TryGetValue(ProxyEnTete, out var v) && IPAddress.TryParse(v, out var ip))
                    ctx.Connection.RemoteIpAddress = ip;
                return suite(ctx);
            });
            next(app);
        };
    }

    private static UsineApi Usine(string? proxy = null)
    {
        var usine = new UsineApi { ServicesSupplementaires = s => s.AddSingleton<IStartupFilter, FixeAdresseDistante>() };
        if (proxy is not null) usine.Configuration["Reseau:ProxysDeConfiance:0"] = proxy;
        return usine;
    }

    private static HttpRequestMessage Connexion(string source, string? poste)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, "api/auth/connexion")
        {
            Content = UsineApi.Xml("<Connexion><Login>inconnu</Login><MotDePasse>faux</MotDePasse></Connexion>")
        };
        r.Headers.Add(ProxyEnTete, source);
        if (poste is not null) r.Headers.Add("X-Forwarded-For", poste);
        return r;
    }

    private static async Task<HttpStatusCode> EnvoyerAsync(HttpClient client, string source, string? poste) =>
        (await client.SendAsync(Connexion(source, poste))).StatusCode;

    [Fact]
    public async Task Chaque_poste_derriere_un_proxy_de_confiance_a_son_propre_quota()
    {
        await using var usine = Usine(Serveur);
        var client = usine.ClientXml();

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, Serveur, "10.10.30.21"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await EnvoyerAsync(client, Serveur, "10.10.30.21"));
        Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, Serveur, "10.10.30.22"));
    }

    [Fact]
    public async Task Un_proxy_ipv4_vu_en_ipv6_mappee_reste_de_confiance()
    {
        // Socket double pile : le back-office 10.10.30.5 arrive en ::ffff:10.10.30.5.
        await using var usine = Usine(Serveur);
        var client = usine.ClientXml();

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, "::ffff:" + Serveur, "10.10.30.21"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await EnvoyerAsync(client, "::ffff:" + Serveur, "10.10.30.21"));
        Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, "::ffff:" + Serveur, "10.10.30.22"));
    }

    [Fact]
    public async Task Une_chaine_trop_longue_ne_remonte_pas_au_dela_de_deux_sauts()
    {
        // Un poste qui forge « victime, poste » : nginx et le back-office n'autorisent que deux sauts, la victime est ignorée.
        await using var usine = Usine(Serveur);
        await EnvoyerAsync(usine.ClientXml(), "127.0.0.1", $"10.10.30.66, 10.10.30.21, {Serveur}");

        var adresses = await usine.BaseAsync(db => db.JournauxAudit.Select(j => j.AdresseIp).ToListAsync());
        Assert.Equal(["10.10.30.21"], adresses);
    }

    [Fact]
    public async Task Le_saut_nginx_puis_back_office_est_lu_sur_deux_niveaux()
    {
        // nginx (loopback) a ajouté l'adresse du back-office derrière celle du poste.
        await using var usine = Usine(Serveur);
        var client = usine.ClientXml();

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, "127.0.0.1", $"10.10.30.21, {Serveur}"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await EnvoyerAsync(client, "127.0.0.1", $"10.10.30.21, {Serveur}"));
        Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, "127.0.0.1", $"10.10.30.22, {Serveur}"));
    }

    [Fact]
    public async Task L_audit_enregistre_l_adresse_du_poste()
    {
        await using var usine = Usine(Serveur);
        await EnvoyerAsync(usine.ClientXml(), Serveur, "10.10.30.21");

        var adresses = await usine.BaseAsync(db => db.JournauxAudit.Select(j => j.AdresseIp).ToListAsync());
        Assert.Equal(["10.10.30.21"], adresses);
    }

    [Fact]
    public async Task Une_source_non_listee_garde_son_adresse_reelle()
    {
        await using var usine = Usine(Serveur);
        var client = usine.ClientXml();

        // Un tiers qui falsifie X-Forwarded-For : l'en-tête est ignoré, il reste sur son propre quota.
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, "10.10.30.99", $"10.10.30.{100 + i}"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await EnvoyerAsync(client, "10.10.30.99", "10.10.30.200"));

        var adresses = await usine.BaseAsync(db => db.JournauxAudit.Select(j => j.AdresseIp).Distinct().ToListAsync());
        Assert.Equal(["10.10.30.99"], adresses);
    }

    [Fact]
    public async Task Sans_proxy_configure_le_serveur_du_back_office_garde_le_quota_partage()
    {
        await using var usine = Usine();
        var client = usine.ClientXml();

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, Serveur, $"10.10.30.{20 + i}"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await EnvoyerAsync(client, Serveur, "10.10.30.50"));
    }

    [Fact]
    public async Task Un_reseau_de_confiance_en_cidr_est_accepte()
    {
        await using var usine = Usine();
        usine.Configuration["Reseau:ReseauxDeConfiance:0"] = "10.10.30.0/24";
        var client = usine.ClientXml();

        for (var i = 0; i < 10; i++) await EnvoyerAsync(client, Serveur, "10.10.30.21");

        Assert.Equal(HttpStatusCode.TooManyRequests, await EnvoyerAsync(client, Serveur, "10.10.30.21"));
        Assert.Equal(HttpStatusCode.Unauthorized, await EnvoyerAsync(client, Serveur, "10.10.30.22"));
    }

    [Fact]
    public async Task Une_adresse_de_proxy_illisible_fait_echouer_le_demarrage()
    {
        await using var usine = Usine("pas-une-adresse");
        var erreur = Assert.Throws<InvalidOperationException>(() => usine.ClientXml());
        Assert.Contains("Reseau:ProxysDeConfiance", erreur.Message);
    }
}
