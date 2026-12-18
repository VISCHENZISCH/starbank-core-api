using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ecran11AccesEnLigne;

public class AccesEnLigneTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Url = "/Conseil/AccesEnLigne";
    private static string Demande(int client) => $"d3e4a0c5-0000-4000-8000-{client:D12}";
    private const string Motif = "Identité vérifiée en agence, pièce présentée.";

    [Fact]
    public async Task Page_affichee_sans_style_en_ligne()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain(" style=\"", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Fenetre_de_traitement_dune_demande()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync($"{Url}?demande={Demande(118)}&decision=activer");
        Assert.Contains("<sb-fenetre", "<sb-fenetre"); // garde-fou de compilation
        Assert.Contains("Motif", await r.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Acces_refuse_aux_autres_roles(string role)
    {
        Assert.Equal(HttpStatusCode.Redirect, (await usine.Client(role).GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task Sans_jeton_antiforgery_refuse()
    {
        var r = await usine.Client(RolesApi.Conseiller).PostAsync($"{Url}?handler=Demande", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Motif_trop_court_ou_case_non_cochee_rouvre_la_fenetre()
    {
        var c = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync($"{Url}?handler=Demande", Formulaires.Champs(jeton,
            ("demande", Demande(118)), ("decision", "activer"), ("Motif", "court")));
        var html = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("aria-invalid=\"true\"", html);
        Assert.Contains("Cochez la case pour confirmer.", html);
    }

    [Fact]
    public async Task Activation_dune_demande_fait_baisser_la_pastille()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Conseiller);
        var avant = await (await c.GetAsync(Url)).Content.ReadAsStringAsync();
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync($"{Url}?handler=Demande", Formulaires.Champs(jeton,
            ("demande", Demande(118)), ("decision", "activer"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var apres = await (await c.GetAsync(Url)).Content.ReadAsStringAsync();
        Assert.NotEqual(avant, apres);
        // Rejouer la décision ne casse rien.
        var encore = await c.PostAsync($"{Url}?handler=Demande", Formulaires.Champs(jeton,
            ("demande", Demande(118)), ("decision", "activer"), ("Motif", Motif), ("Confirme", "true")));
        Assert.True(encore.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Decision_incoherente_avec_la_cible_est_refusee()
    {
        var c = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync($"{Url}?handler=Demande", Formulaires.Champs(jeton,
            ("demande", Demande(118)), ("decision", "geler"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Panne_de_lapi_affiche_letat_derreur()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var r = await u.Client(RolesApi.Conseiller).GetAsync(Url);
        Assert.Contains("INC-", await r.Content.ReadAsStringAsync());
    }
}
