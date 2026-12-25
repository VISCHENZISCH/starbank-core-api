using System.Net;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Connexion;

/// <summary>Page ouverte par le lien à usage unique : anonyme, sans session, et le lien reste hors des adresses.</summary>
public class ChoixMotDePasseTests
{
    private const string Page = "/ChoisirMotDePasse";
    private const string Bon = "un-bon-mot-de-passe-9";
    private const string Lien = FakeAuthApi.LienDemonstration;

    private sealed class Panne(HttpStatusCode statut) : IChoixMotDePasseApi
    {
        public Task<bool> ChoisirAsync(string jeton, string nouveauMotDePasse, CancellationToken ct) => throw new ApiCoreException(statut, "panne");
    }

    private static async Task<HttpResponseMessage> EnvoyerAsync(HttpClient c, string lien, string nouveau = Bon, string confirmation = Bon) =>
        await c.PostAsync(Page, Formulaires.Champs(await Formulaires.JetonAsync(c, Page),
            ("Jeton", lien), ("NouveauMotDePasse", nouveau), ("Confirmation", confirmation)));

    private static async Task<string> HtmlAsync(HttpResponseMessage r) => WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

    [Fact]
    public async Task La_page_s_ouvre_sans_session_et_n_est_gardee_par_aucun_cache()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client().GetAsync(Page);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        var html = await HtmlAsync(r);
        Assert.Contains("js/lien.", html);
        Assert.Contains("Entre 12 et 128 caractères.", html);
        Assert.DoesNotContain("Différent du mot de passe actuel.", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Le_mot_de_passe_choisi_renvoie_a_la_connexion_sans_ouvrir_de_session()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client();

        var r = await EnvoyerAsync(c, Lien);

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Connexion?motif=mot-de-passe-change", r.Headers.Location!.OriginalString);
        Assert.DoesNotContain(r.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [], x => x.StartsWith("__Host-starbank="));
        Assert.Contains(ConnexionModel.MessageMotDePasseChange, await HtmlAsync(await c.GetAsync(r.Headers.Location)));
    }

    [Fact]
    public async Task Une_faute_de_saisie_garde_le_lien_mais_jamais_le_mot_de_passe()
    {
        await using var u = new UsineBackOffice();
        var html = await HtmlAsync(await EnvoyerAsync(u.Client(), Lien, Bon, Bon + "x"));

        Assert.Contains("La confirmation ne correspond pas", html);
        Assert.Contains($"value=\"{Lien}\"", html);
        Assert.DoesNotContain(Bon, html);
    }

    [Theory]
    [InlineData("")]
    [InlineData("lien-inconnu")]
    public async Task Un_lien_absent_ou_refuse_dit_quoi_faire(string lien)
    {
        await using var u = new UsineBackOffice();
        Assert.Contains(ChoisirMotDePasseModel.MessageLienInvalide, await HtmlAsync(await EnvoyerAsync(u.Client(), lien)));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, ChoisirMotDePasseModel.MessageLienInvalide)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ConnexionModel.MessageIndisponible)]
    [InlineData(HttpStatusCode.TooManyRequests, ConnexionModel.MessageTropDeTentatives)]
    public async Task Les_erreurs_de_l_api_sont_expliquees(HttpStatusCode statut, string message)
    {
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IChoixMotDePasseApi>(new Panne(statut)));
        Assert.Contains(message, await HtmlAsync(await EnvoyerAsync(u.Client(), Lien)));
    }

    [Fact]
    public async Task Le_formulaire_exige_le_jeton_antiforgery()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client().PostAsync(Page, new FormUrlEncodedContent(
            [new("Jeton", Lien), new("NouveauMotDePasse", Bon), new("Confirmation", Bon)]));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }
}
