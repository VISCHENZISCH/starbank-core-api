using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Comptabilite.Transactions;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Comptabilite;

public class ControleTests
{
    private const string Url = VueControle.UrlBase;
    private const string Motif = "Billet de 10 000 F rendu en trop, client rappelé.";

    private static string Action(int n) => VueControle.Adresse(FakeControleApi.IdDe(n)) + "&handler=Expliquer";

    private static async Task<string> PageAsync(HttpClient c, string url = Url)
    {
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task La_page_montre_les_soldes_faux_et_les_caisses()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Comptable);
        var html = await PageAsync(c);
        Assert.Contains("SB-0104-2271-88", html);
        Assert.Contains("+50 000 F", html.Replace('\u202f', ' ').Replace('\u00a0', ' '));
        Assert.Contains("Le guichetier peut la clôturer. S'il est absent, faites-le ici.", html);
        Assert.Contains("4 points à contrôler", await PageAsync(c, "/Notifications"));
        Assert.DoesNotContain(" style=\"", html);
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        await using var u = new UsineBackOffice();
        Assert.Equal("/AccesRefuse", (await u.Client(role).GetAsync(Url)).Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("vide", "Tous les soldes sont justes")]
    [InlineData("erreur", "Impossible de faire le contrôle")]
    public async Task Rien_a_signaler_et_panne(string etat, string attendu)
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = etat;
        Assert.Contains(attendu, await PageAsync(u.Client(RolesApi.Comptable)));
    }

    [Fact]
    public async Task Expliquer_demande_un_motif_et_une_confirmation_puis_ne_se_refait_pas()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Comptable);
        Assert.Contains("fenetre-explication", await PageAsync(c, VueControle.Adresse(FakeControleApi.IdDe(1))));
        Assert.DoesNotContain("fenetre-explication", await PageAsync(c, VueControle.Adresse(FakeControleApi.IdDe(3)))); // non clôturée
        var jeton = await Formulaires.JetonAsync(c, VueControle.Adresse(FakeControleApi.IdDe(1)));

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(Action(1), Formulaires.Champs(jeton, ("Motif", "court"), ("Confirme", "true")))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(Action(1), Formulaires.Champs(jeton, ("Motif", Motif)))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(Action(1), Formulaires.Champs(jeton, ("Motif", Motif), ("Confirme", "true")))).StatusCode);
        var html = await PageAsync(c);
        Assert.Contains(Motif, html);
        Assert.Contains("3 points à contrôler", await PageAsync(c, "/Notifications"));

        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(Action(1), Formulaires.Champs(jeton, ("Motif", Motif), ("Confirme", "true")))).StatusCode);
        Assert.Contains("n'a pas ou plus d'écart", await PageAsync(c));
    }

    /// <summary>Le comptable compte la caisse de l'absent ; l'écart trouvé doit être expliqué par quelqu'un d'autre.</summary>
    [Fact]
    public async Task Cloturer_pour_un_absent_puis_l_ecart_attend_une_autre_personne()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Comptable);
        var url = VueControle.AdresseCloture(FakeControleApi.IdDe(3));
        var fenetre = await PageAsync(c, url);
        Assert.Contains("fenetre-cloture", fenetre);
        Assert.DoesNotContain(FakeControleApi.AttenduOubliee.ToString("#,0", StarBank.BackOffice.Commun.Formatage.Format.Nombres), fenetre); // compte à l'aveugle
        Assert.DoesNotContain("fenetre-cloture", await PageAsync(c, VueControle.AdresseCloture(FakeControleApi.IdDe(1)))); // déjà clôturée
        var jeton = await Formulaires.JetonAsync(c, url);
        Task<HttpResponseMessage> Envoyer(params (string, string)[] champs) => c.PostAsync(url + "&handler=Cloturer", Formulaires.Champs(jeton, champs));

        Assert.Equal(HttpStatusCode.OK, (await Envoyer(("Especes", ""), ("Motif", Motif), ("Confirme", "true"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Envoyer(("Especes", "1 240 000"), ("Motif", Motif))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Envoyer(("Especes", "1 240 000"), ("Motif", Motif), ("Confirme", "true"))).StatusCode);

        var html = await PageAsync(c);
        Assert.Contains("Caisse clôturée", html);
        Assert.Contains("une autre personne doit expliquer l'écart", html);
        Assert.DoesNotContain("fenetre-explication", await PageAsync(c, VueControle.Adresse(FakeControleApi.IdDe(3))));
        Assert.Equal(HttpStatusCode.Redirect, (await Envoyer(("Especes", "0"), ("Motif", Motif), ("Confirme", "true"))).StatusCode);
        Assert.Contains("déjà clôturée", await PageAsync(c));
    }

    [Fact]
    public async Task Expliquer_sans_jeton_antiforgery_est_refuse()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Comptable).PostAsync(Action(1), new FormUrlEncodedContent([new("Motif", Motif), new("Confirme", "true")]));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }
}
