using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ossature;

public class OssatureIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    [Fact]
    public async Task Un_visiteur_anonyme_est_renvoye_vers_la_connexion()
    {
        var reponse = await usine.Client().GetAsync("/AVenir");
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.StartsWith("/Connexion", reponse.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Chaque_reponse_porte_les_en_tetes_de_securite()
    {
        var reponse = await usine.Client(RolesApi.Conseiller).GetAsync("/AVenir?ecran=Comptes");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var csp = Assert.Single(reponse.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self'", csp);
        Assert.Contains("style-src 'self'", csp);
        Assert.DoesNotContain("unsafe-inline", csp);
        Assert.Equal("nosniff", Assert.Single(reponse.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(reponse.Headers.GetValues("X-Frame-Options")));
    }

    [Fact]
    public async Task Le_menu_ne_montre_que_les_modules_du_role()
    {
        var conseiller = await (await usine.Client(RolesApi.Conseiller).GetAsync("/AVenir")).Content.ReadAsStringAsync();
        Assert.Contains("Mes clients", conseiller);
        Assert.DoesNotContain("Transactions en attente", conseiller);

        var comptable = await (await usine.Client(RolesApi.Comptable).GetAsync("/AVenir")).Content.ReadAsStringAsync();
        Assert.Contains("Transactions en attente", comptable);
        Assert.DoesNotContain("Mes clients", comptable);
    }

    [Fact]
    public async Task Les_vues_n_ont_ni_style_ni_script_inline()
    {
        var html = await (await usine.Client(RolesApi.Administrateur).GetAsync("/AVenir")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(" style=\"", html);
        Assert.DoesNotMatch(@"<script(?![^>]*\ssrc=)[^>]*>", html);
        Assert.DoesNotMatch(@"\son[a-z]+=""", html);
    }

    [Fact]
    public async Task Le_tableau_de_bord_renvoie_le_comptable_vers_son_module()
    {
        var reponse = await usine.Client(RolesApi.Comptable).GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/Comptabilite/TransactionsEnAttente", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task La_deconnexion_exige_un_jeton_antiforgery()
    {
        var reponse = await usine.Client(RolesApi.Conseiller).PostAsync("/Deconnexion", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }
}
