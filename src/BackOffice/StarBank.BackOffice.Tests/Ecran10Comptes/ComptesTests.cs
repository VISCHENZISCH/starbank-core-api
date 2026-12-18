using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ecran10Comptes;

public class ComptesTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    [Fact]
    public void Part_d_epargne_arrondie_au_plus_proche_et_non_au_pair()
    {
        // 1 compte d'épargne sur 8 : 12,5 % s'affiche 13 %, comme les autres pourcentages du back-office.
        var p = new StarBank.BackOffice.Conseil.ApiCore.PortefeuilleComptes(
            new StarBank.BackOffice.Conseil.ApiCore.ResumeComptes(8, 0m, 7, 1, 0, 0), [], 0, 1, 20);
        var vue = StarBank.BackOffice.Conseil.Comptes.VueComptes.Depuis(p, null, null, null, DateTimeOffset.UtcNow);
        Assert.StartsWith("13 %", vue.Kpis[2].Sous);
    }

    [Fact]
    public async Task Liste_du_portefeuille()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync("/Conseil/Comptes");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("CPT-0091", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Recherche_htmx_renvoie_un_fragment()
    {
        var q = new HttpRequestMessage(HttpMethod.Get, "/Conseil/Comptes?q=CPT-0091");
        q.Headers.Add("HX-Request", "true");
        q.Headers.Add("HX-Target", "resultats-comptes");
        var r = await usine.Client(RolesApi.Conseiller).SendAsync(q);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("CPT-0091", html);
        Assert.DoesNotContain("<html", html);
    }

    [Fact]
    public async Task Detail_dun_compte()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync("/Conseil/Comptes/CPT-0091");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("CPT-0091", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Compte_inconnu_donne_404()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync("/Conseil/Comptes/CPT-9999");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Theory]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.Comptable)]
    public async Task Acces_refuse_aux_autres_roles(string role)
    {
        Assert.Equal(HttpStatusCode.Redirect, (await usine.Client(role).GetAsync("/Conseil/Comptes")).StatusCode);
    }

    [Fact]
    public async Task Panne_de_lapi_affiche_letat_derreur()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var r = await u.Client(RolesApi.Conseiller).GetAsync("/Conseil/Comptes");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("INC-", await r.Content.ReadAsStringAsync());
    }
}
