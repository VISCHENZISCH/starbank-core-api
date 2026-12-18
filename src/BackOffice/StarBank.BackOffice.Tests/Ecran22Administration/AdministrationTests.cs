using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ecran22Administration;

public class AdministrationTests
{
    private static async Task<string> PageAsync(UsineBackOffice u, string url)
    {
        var r = await u.Client(RolesApi.Administrateur).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/Administration/TableauDeBord")]
    [InlineData("/Administration/Journal")]
    [InlineData("/Administration/Journal?periode=30j&filtre=sensibles&q=valid")]
    [InlineData("/Administration/Postes")]
    [InlineData("/Administration/Parametres")]
    public async Task Pages_affichees_sans_style_en_ligne(string url)
    {
        await using var u = new UsineBackOffice();
        Assert.DoesNotContain(" style=\"", await PageAsync(u, url));
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Comptable)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(role).GetAsync("/Administration/Journal");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/AccesRefuse", r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Tableau_de_bord_montre_sessions_et_statistiques()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u, "/Administration/TableauDeBord");
        Assert.Contains("Sessions ouvertes", html);
        Assert.Contains("EMPLOYÉS ACTIFS", html);
    }

    [Theory]
    [InlineData("/Administration/TableauDeBord")]
    [InlineData("/Administration/Journal")]
    [InlineData("/Administration/Parametres")]
    public async Task Panne_de_l_api_bandeau_d_erreur(string url)
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        Assert.Contains("Référence", await PageAsync(u, url));
    }

    [Fact]
    public async Task Journal_vide_message_dedie()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "vide";
        Assert.Contains("Aucune entrée", await PageAsync(u, "/Administration/Journal"));
    }

    [Fact]
    public async Task Journal_fragment_htmx_sans_gabarit()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur);
        c.DefaultRequestHeaders.Add("HX-Request", "true");
        var html = await (await c.GetAsync("/Administration/Journal?filtre=refus")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("<html", html);
        Assert.Contains("hx-swap-oob", html);
    }

    [Fact]
    public async Task Export_csv_avec_bom_et_entetes()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Administrateur).GetAsync("/Administration/Journal?handler=Csv&periode=30j");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("text/csv", r.Content.Headers.ContentType!.ToString());
        var octets = await r.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, octets[..3]);
        Assert.StartsWith("Date;Employé;Action", Encoding.UTF8.GetString(octets[3..]));
    }

    [Fact]
    public async Task Export_csv_interdit_aux_autres_roles()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Comptable).GetAsync("/Administration/Journal?handler=Csv");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("simple", "simple")]
    public void Cellule_csv_protegee(string entree, string attendu) => Assert.Equal(attendu, VueJournalAudit.Cellule(entree));

    [Fact]
    public async Task Api_factice_filtre_sensibles_et_pagine()
    {
        var api = new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var tous = await api.RechercherAuditAsync(new(PeriodeAudit.TrenteJours, FiltreAudit.Tous, null, 1, 20), CancellationToken.None);
        var sens = await api.RechercherAuditAsync(new(PeriodeAudit.TrenteJours, FiltreAudit.Sensibles, null, 1, 20), CancellationToken.None);
        Assert.True(tous.Total > sens.Total && sens.Total > 0);
        Assert.Equal(20, tous.Entrees.Count);
        Assert.All(sens.Entrees, e => Assert.True(ClassementAudit.EstSensible(e)));
    }

    [Fact]
    public void Configuration_des_postes()
    {
        var c = new ConfigurationPostes { ReseauxInternes = ["10.10.30.0/24"], Noms = [new() { Adresse = "10.10.30.12", Nom = "Poste 12" }] };
        Assert.True(c.EstInterne("10.10.30.7"));
        Assert.False(c.EstInterne("192.168.1.1"));
        Assert.False(c.EstInterne("pas-une-ip"));
        Assert.Equal("Poste 12", c.NomDe("10.10.30.12"));
    }

    [Fact]
    public void Il_y_a()
    {
        var m = DateTimeOffset.UtcNow;
        Assert.Equal("à l'instant", VueTableauDeBordAdmin.IlYA(m.AddSeconds(-10), m));
        Assert.Equal("il y a 3 min", VueTableauDeBordAdmin.IlYA(m.AddMinutes(-3), m));
        Assert.Equal("il y a 2 h 05", VueTableauDeBordAdmin.IlYA(m.AddMinutes(-125), m));
    }
}
