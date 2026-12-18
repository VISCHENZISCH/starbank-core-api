using System.Net;
using Microsoft.AspNetCore.Http;
using StarBank.BackOffice.Commun.ApiCore;

namespace StarBank.BackOffice.Tests.Ossature;

public class AdressePosteHandlerTests
{
    private sealed class Capture : HttpMessageHandler
    {
        public HttpRequestMessage? Requete { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requete = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class Accesseur(HttpContext? contexte) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = contexte;
    }

    private static async Task<HttpRequestMessage> EnvoyerAsync(string? adresse, string? enTeteExistant = null, bool sansContexte = false)
    {
        HttpContext? contexte = null;
        if (!sansContexte)
        {
            contexte = new DefaultHttpContext();
            contexte.Connection.RemoteIpAddress = adresse is null ? null : IPAddress.Parse(adresse);
        }
        var capture = new Capture();
        var client = new HttpClient(new AdressePosteHandler(new Accesseur(contexte)) { InnerHandler = capture });
        var requete = new HttpRequestMessage(HttpMethod.Get, "http://api/test");
        if (enTeteExistant is not null) requete.Headers.TryAddWithoutValidation(AdressePosteHandler.EnTete, enTeteExistant);
        await client.SendAsync(requete);
        return capture.Requete!;
    }

    [Fact]
    public async Task Pose_l_adresse_du_poste()
    {
        var r = await EnvoyerAsync("10.10.30.21");
        Assert.Equal("10.10.30.21", Assert.Single(r.Headers.GetValues(AdressePosteHandler.EnTete)));
    }

    [Fact]
    public async Task Remplace_un_en_tete_existant_au_lieu_de_le_completer()
    {
        var r = await EnvoyerAsync("10.10.30.21", enTeteExistant: "6.6.6.6, 7.7.7.7");
        Assert.Equal("10.10.30.21", Assert.Single(r.Headers.GetValues(AdressePosteHandler.EnTete)));
    }

    [Fact]
    public async Task Normalise_l_ipv4_mappee_en_ipv6()
    {
        var r = await EnvoyerAsync("::ffff:10.10.30.21");
        Assert.Equal("10.10.30.21", Assert.Single(r.Headers.GetValues(AdressePosteHandler.EnTete)));
    }

    [Fact]
    public async Task Conserve_une_adresse_ipv6()
    {
        var r = await EnvoyerAsync("::1");
        Assert.Equal("::1", Assert.Single(r.Headers.GetValues(AdressePosteHandler.EnTete)));
    }

    [Fact]
    public async Task Sans_contexte_http_n_ajoute_rien()
    {
        var r = await EnvoyerAsync(null, sansContexte: true);
        Assert.False(r.Headers.Contains(AdressePosteHandler.EnTete));
    }

    [Fact]
    public async Task Sans_contexte_http_retire_quand_meme_un_en_tete_existant()
    {
        var r = await EnvoyerAsync(null, enTeteExistant: "6.6.6.6", sansContexte: true);
        Assert.False(r.Headers.Contains(AdressePosteHandler.EnTete));
    }

    [Fact]
    public async Task Adresse_distante_inconnue_n_ajoute_rien()
    {
        var r = await EnvoyerAsync(null);
        Assert.False(r.Headers.Contains(AdressePosteHandler.EnTete));
    }
}
