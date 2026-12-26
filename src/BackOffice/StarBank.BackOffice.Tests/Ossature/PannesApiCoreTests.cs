using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Exploitation;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.RH.ApiCore;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ossature;

/// <summary>Ce que voit l'employé, et ce que dit le journal, quand la liaison avec l'API Core casse.</summary>
public class PannesApiCoreTests
{
    private sealed class Reseau(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reponse) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct) => reponse(requete, ct);
    }

    /// <summary>Corps qui commence normalement, puis se coupe ou ne finit jamais.</summary>
    private sealed class CorpsCoupe(bool muet) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream flux, TransportContext? contexte) => await SerializeToStreamAsync(flux, contexte, default);

        protected override async Task SerializeToStreamAsync(Stream flux, TransportContext? contexte, CancellationToken ct)
        {
            await flux.WriteAsync("<Employes><Employe>"u8.ToArray(), ct);
            if (muet) await Task.Delay(Timeout.Infinite, ct);
            throw new IOException("Connexion réinitialisée (test).");
        }

        protected override bool TryComputeLength(out long longueur) { longueur = 0; return false; }
    }

    private static HttpResponseMessage Ok(HttpContent corps) => new(HttpStatusCode.OK) { Content = corps };
    private static StringContent Texte(string corps, string type = "application/xml") => new(corps, Encoding.UTF8, type);

    private static Task<IReadOnlyList<Employe>> ListerAsync(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reponse, CancellationToken ct = default) =>
        new HttpEmployesApi(new HttpClient(new Reseau(reponse)) { BaseAddress = new Uri("https://api-core.test/"), Timeout = TimeSpan.FromMilliseconds(300) }).ListerAsync(ct);

    // ---------- Client XML ----------

    [Theory]
    [InlineData("", "application/xml")]
    [InlineData("<Employes><Employe>", "application/xml")]
    [InlineData("<html><body>Bad gateway<br></body></html>", "text/html")]
    [InlineData("<Autre/>", "application/xml")]
    [InlineData("<Employes><Employe><Id>pas-un-guid</Id></Employe></Employes>", "application/xml")]
    public async Task Une_reponse_illisible_est_une_panne_de_l_API_et_non_un_plantage(string corps, string type)
    {
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => ListerAsync((_, _) => Task.FromResult(Ok(Texte(corps, type)))));

        Assert.Equal(502, e.CodeAffiche);
        Assert.True(e.EstIndisponible);
    }

    [Theory]
    [InlineData(false, "liaison interrompue")]
    [InlineData(true, "pas répondu à temps")]
    public async Task Une_reponse_coupee_ou_qui_ne_finit_pas_est_une_panne(bool muet, string message)
    {
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => ListerAsync((_, _) => Task.FromResult(Ok(new CorpsCoupe(muet)))));

        Assert.Equal(503, e.CodeAffiche);
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public async Task L_employe_qui_quitte_la_page_n_est_pas_une_panne()
    {
        using var depart = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ListerAsync(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Ok(Texte(""));
        }, depart.Token));
    }

    [Theory]
    [InlineData(HttpRequestError.SecureConnectionError, "certificat")]
    [InlineData(HttpRequestError.ConnectionError, "connexion impossible")]
    [InlineData(HttpRequestError.NameResolutionError, "nom d'hôte")]
    public async Task Le_message_du_journal_nomme_la_cause(HttpRequestError erreur, string cause)
    {
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => ListerAsync((_, _) => throw new HttpRequestException(erreur)));
        Assert.Contains(cause, e.Message);
    }

    // ---------- Écrans ----------

    private sealed class AuthEnPanne(HttpStatusCode? statut) : IAuthApi, ISecondFacteurApi
    {
        public Task<Defi?> ConnexionAsync(string login, string motDePasse, CancellationToken ct) => throw new ApiCoreException(statut, "Panne (test).");
        public Task<Authentification?> VerifierCodeAsync(string jetonDefi, string code, CancellationToken ct) => throw new ApiCoreException(statut, "Panne (test).");
    }

    [Theory]
    [InlineData(null, ConnexionModel.MessageIndisponible)]
    [InlineData(HttpStatusCode.BadGateway, ConnexionModel.MessageIndisponible)]
    [InlineData(HttpStatusCode.TooManyRequests, ConnexionModel.MessageTropDeTentatives)]
    public async Task La_connexion_dit_ce_qui_se_passe(HttpStatusCode? statut, string message)
    {
        await using var usine = new UsineBackOffice();
        usine.Remplacements.Add(s => s.AddSingleton<IAuthApi>(new AuthEnPanne(statut)));
        var client = usine.Client();
        var jeton = await Formulaires.JetonAsync(client, "/Connexion");

        var html = await (await client.PostAsync("/Connexion", Formulaires.Champs(jeton, ("Identifiant", "admin"), ("MotDePasse", "peu-importe")))).Content.ReadAsStringAsync();

        Assert.Contains(message, WebUtility.HtmlDecode(html));
    }

    [Fact]
    public async Task Un_formulaire_perime_l_explique()
    {
        await using var usine = new UsineBackOffice();
        var r = await usine.Client().PostAsync("/Connexion", new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("Formulaire expiré", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    /// <summary>Cookie expiré : htmx suivrait la redirection et glisserait la page de connexion dans le tableau.</summary>
    [Fact]
    public async Task Un_filtre_apres_expiration_du_cookie_recharge_toute_la_page()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client();
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Conseil/Clients")).StatusCode);
        client.DefaultRequestHeaders.Add("HX-Request", "true");

        var r = await client.GetAsync("/Conseil/Clients");

        Assert.Equal(JetonRefuseMiddleware.UrlConnexion, Assert.Single(r.Headers.GetValues("HX-Redirect")));
        Assert.Empty(await r.Content.ReadAsStringAsync());
    }

    // ---------- Mise en service ----------

    private static UsineBackOffice AvecReseau(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reponse)
    {
        var usine = new UsineBackOffice();
        usine.Remplacements.Add(s => s.PostConfigureAll<HttpClientFactoryOptions>(o =>
            o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new Reseau(reponse))));
        return usine;
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable)]
    public async Task Les_sondes_separent_le_back_office_de_l_API(HttpStatusCode api, HttpStatusCode attendu)
    {
        await using var usine = AvecReseau((q, _) =>
        {
            Assert.Equal("https://api-core.test/health", q.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(api));
        });
        var client = usine.Client();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(MiseEnService.Sante)).StatusCode);
        Assert.Equal(attendu, (await client.GetAsync(MiseEnService.SanteApi)).StatusCode);
    }

    private static readonly Dictionary<string, string?> SansFactices = new[]
        { "Clients", "TableauDeBord", "TransactionsEnAttente", "Auth", "Guichet", "Controle", "Rapprochements", "RH", "Administration", "Avatars" }
        .ToDictionary(n => "ApiCore:Factices:" + n, string? (_) => "false");

    private static UsineBackOffice Production(params (string Cle, string Valeur)[] reglages)
    {
        var usine = new UsineProduction();
        usine.Remplacements.Add(s => s.PostConfigureAll<HttpClientFactoryOptions>(o =>
            o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new Reseau((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))))));
        foreach (var (cle, valeur) in SansFactices) usine.Configuration[cle] = valeur;
        foreach (var (cle, valeur) in reglages) usine.Configuration[cle] = valeur;
        return usine;
    }

    private sealed class UsineProduction : UsineBackOffice
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment("Production");
        }
    }

    [Theory]
    [InlineData("ApiCore:Factices:Auth", "true", "Factices")]
    [InlineData("ApiCore:Factices:Rapprochements", "true", "Factices")]
    [InlineData("ApiCore:BaseUrl", "http://10.10.20.20/", "https")]
    [InlineData("ApiCore:BaseUrl", "https://10.10.20.20/api", "terminée")]
    [InlineData("Redis:Adresse", "127.0.0.1:6379", "Redis:MotDePasse")]
    [InlineData("Redis:Adresse", "10.10.30.40:6379", "locale")]
    public async Task La_production_refuse_une_configuration_dangereuse(string cle, string valeur, string raison)
    {
        await using var usine = Production((cle, valeur));
        var e = Assert.Throws<OptionsValidationException>(() => usine.Client());
        Assert.Contains(raison, e.Message);
    }

    [Fact]
    public async Task La_production_demarre_et_garde_ses_cles()
    {
        var dossier = Directory.CreateTempSubdirectory("starbank-cles-");
        try
        {
            await using var usine = Production(("BackOffice:DossierCles", dossier.FullName));
            Assert.Equal(HttpStatusCode.OK, (await usine.Client().GetAsync("/Connexion")).StatusCode);
            Assert.NotEmpty(dossier.GetFiles("key-*.xml"));
        }
        finally { dossier.Delete(recursive: true); }
    }
}
