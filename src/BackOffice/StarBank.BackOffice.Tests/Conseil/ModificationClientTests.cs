using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Conseil;

public class ModificationClientTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private static readonly Guid Houenou = Guid.Parse("3b0d6c1e-0000-4000-8000-000000000231");
    private static string Url => $"/Conseil/Clients/{Houenou}/Modifier";
    private static string Fiche => $"/Conseil/Clients/{Houenou}";
    private const string Motif = "Changement de numéro signalé par le client en agence.";

    [Fact]
    public async Task Page_de_modification_affichee()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("Modifier la fiche", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task La_fiche_ne_renvoie_plus_vers_a_venir()
    {
        var html = await (await usine.Client(RolesApi.Conseiller).GetAsync(Fiche)).Content.ReadAsStringAsync();
        Assert.DoesNotContain("AVenir?ecran=Compte", html);
        Assert.DoesNotContain("AVenir?ecran=Modifier", html);
        Assert.DoesNotContain("AVenir?ecran=Code", html);
        Assert.Contains("/Modifier", html);
    }

    [Fact]
    public async Task Client_inconnu_donne_404()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync($"/Conseil/Clients/{Guid.NewGuid()}/Modifier");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task Acces_refuse_aux_autres_roles()
    {
        Assert.Equal(HttpStatusCode.Redirect, (await usine.Client(RolesApi.Guichetier).GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task Sans_jeton_antiforgery_refuse()
    {
        var r = await usine.Client(RolesApi.Conseiller).PostAsync(Url, new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Motif_et_confirmation_obligatoires()
    {
        var c = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync(Url, Formulaires.Champs(jeton, ("Telephone", "01 96 11 22 33"), ("Motif", "court")));
        var html = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Cochez la case pour confirmer.", html);
    }

    [Fact]
    public async Task Modification_valide_redirige_vers_la_fiche()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync(Url, Formulaires.Champs(jeton,
            ("Telephone", "01 96 11 22 33"), ("Email", ""), ("Adresse", "Cotonou, Akpakpa"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.EndsWith(Fiche, r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Fenetre_du_nouveau_code_puis_envoi()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Conseiller);
        var html = await (await c.GetAsync(Fiche + "?fenetre=code")).Content.ReadAsStringAsync();
        Assert.Contains("nouveau code", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("part par e-mail à", html);
        Assert.DoesNotContain("SMS", html);
        var jeton = await Formulaires.JetonAsync(c, Fiche);
        var r = await c.PostAsync(Fiche + "?handler=Code", Formulaires.Champs(jeton, ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
    }
}
