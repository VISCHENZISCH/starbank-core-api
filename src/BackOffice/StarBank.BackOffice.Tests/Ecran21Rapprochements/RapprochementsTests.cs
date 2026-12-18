using System.Net;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ecran21Rapprochements;

public class RapprochementsTests
{
    private const string Url = "/Comptabilite/Rapprochements";

    private static async Task<string> PageAsync(UsineBackOffice u, string url = Url, string role = RolesApi.Comptable)
    {
        var r = await u.Client(role).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Page_affichee_avec_ecarts_et_sans_style_en_ligne()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u);
        Assert.Contains("Rapprochements", html);
        Assert.Contains("TRX-88155", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Le_menu_de_la_comptabilite_pointe_vers_la_page()
    {
        await using var u = new UsineBackOffice();
        Assert.Contains("/Comptabilite/Rapprochements", await PageAsync(u));
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(role).GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/AccesRefuse", r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Panne_de_l_api_bandeau_d_erreur()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var html = await PageAsync(u);
        Assert.Contains("Référence", html);
    }

    [Fact]
    public async Task Justifier_sans_jeton_antiforgery_refuse()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Comptable).PostAsync($"{Url}?handler=Justifier&justifier={FakeRapprochementsApi.IdDe(3)}",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Motif"] = "x" }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Justifier_avec_motif_court_reste_sur_la_fenetre()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync($"{Url}?handler=Justifier&justifier={FakeRapprochementsApi.IdDe(3)}",
            Formulaires.Champs(jeton, ("Motif", "trop court"), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Justifier_sans_confirmation_reste_sur_la_fenetre_puis_confirmee_redirige()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var motif = "Écart de 50 000 F expliqué par des frais de compensation facturés par la banque correspondante";
        var url = $"{Url}?handler=Justifier&justifier={FakeRapprochementsApi.IdDe(3)}";
        var sans = await c.PostAsync(url, Formulaires.Champs(jeton, ("Motif", motif)));
        Assert.Equal(HttpStatusCode.OK, sans.StatusCode);
        var avec = await c.PostAsync(url, Formulaires.Champs(jeton, ("Motif", motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, avec.StatusCode);
        Assert.Contains("Justifié", await PageAsync(u));
    }
}
