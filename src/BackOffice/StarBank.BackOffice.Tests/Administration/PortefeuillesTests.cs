using System.Net;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Administration;

public class PortefeuillesTests
{
    private const string Url = VuePortefeuilles.UrlBase;
    private const string Motif = "Départ du conseiller, clients repris par un collègue.";

    private static string Donner(string de) => VuePortefeuilles.Adresse(de) + "&handler=Transferer";

    private static async Task<string> PageAsync(HttpClient c, string url = Url)
    {
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Donner_les_clients_d_un_conseiller_parti()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur);
        var parti = FakePortefeuillesApi.IdDe(4).ToString();
        Assert.Contains("Compte désactivé", await PageAsync(c));
        var fenetre = await PageAsync(c, VuePortefeuilles.Adresse(parti));
        Assert.Contains("fenetre-transfert", fenetre);
        Assert.DoesNotContain($"value=\"{parti}\"", fenetre); // celui qui part ne se reçoit pas lui-même
        Assert.DoesNotContain(" style=\"", fenetre);

        var jeton = await Formulaires.JetonAsync(c, VuePortefeuilles.Adresse(parti));
        var vers = ("Vers", FakePortefeuillesApi.IdDe(3).ToString());
        foreach (var champs in new (string, string)[][] { [("Motif", Motif), ("Confirme", "true")], [vers, ("Motif", "court"), ("Confirme", "true")], [vers, ("Motif", Motif)] })
            Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(Donner(parti), Formulaires.Champs(jeton, champs))).StatusCode);

        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(Donner(parti), Formulaires.Champs(jeton, vers, ("Motif", Motif), ("Confirme", "true")))).StatusCode);
        var apres = await PageAsync(c);
        Assert.Contains("87 clients donnés", apres);
        Assert.DoesNotContain("Compte désactivé", apres);
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(Donner("aucun"), Formulaires.Champs(jeton, vers, ("Motif", Motif), ("Confirme", "true")))).StatusCode);
        Assert.DoesNotContain("Personne ne les suit", await PageAsync(c));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync(Donner("autre"), Formulaires.Champs(jeton, vers))).StatusCode);
    }

    [Theory]
    [InlineData("vide", "Aucun conseiller")]
    [InlineData("erreur", "Impossible de charger les portefeuilles")]
    public async Task Vide_et_panne(string etat, string attendu)
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = etat;
        Assert.Contains(attendu, await PageAsync(u.Client(RolesApi.Administrateur)));
    }

    [Theory]
    [InlineData(RolesApi.RH)]
    [InlineData(RolesApi.Conseiller)]
    public async Task Reserve_a_l_administrateur(string role)
    {
        await using var u = new UsineBackOffice();
        Assert.Equal("/AccesRefuse", (await u.Client(role).GetAsync(Url)).Headers.Location!.OriginalString);
    }
}
