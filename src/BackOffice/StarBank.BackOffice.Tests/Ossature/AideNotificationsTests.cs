using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ossature;

/// <summary>Écrans Aide et Notifications, et back-office sans les données de démonstration des rapprochements.</summary>
public class AideNotificationsTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private static async Task<string> LireAsync(UsineBackOffice u, string role, string url)
    {
        var reponse = await u.Client(role).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        return WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(RolesApi.Guichetier, "Puis-je rouvrir ma caisse", "Je ne trouve pas un client.")]
    [InlineData(RolesApi.Conseiller, "Je ne trouve pas un client.", "Puis-je rouvrir ma caisse")]
    [InlineData(RolesApi.Comptable, "Quand l'argent bouge-t-il ?", "Je ne trouve pas un client.")]
    [InlineData(RolesApi.RH, "Pourquoi ne puis-je pas créer un comptable ?", "Quand l'argent bouge-t-il ?")]
    public async Task L_aide_repond_au_metier_de_l_employe_et_a_la_connexion(string role, string present, string absent)
    {
        var html = await LireAsync(usine, role, "/Aide");
        Assert.Contains(present, html);
        Assert.Contains("Mon compte est verrouillé.", html);
        Assert.DoesNotContain(absent, html);
        Assert.DoesNotContain("AVenir", html);
    }

    [Fact]
    public async Task L_administrateur_a_l_aide_de_tous_les_metiers()
    {
        var html = await LireAsync(usine, RolesApi.Administrateur, "/Aide");
        Assert.All(new[] { "aide-guichet", "aide-conseil", "aide-comptabilite", "aide-rh", "aide-administration", "aide-connexion" },
            id => Assert.Contains($"id=\"{id}\"", html));
        Assert.Contains($"<span>{RolesApi.Libelle(RolesApi.Administrateur)}</span>", html); // fil d'Ariane : son métier, pas le premier module
    }

    [Fact]
    public async Task Le_fil_d_ariane_d_un_administrateur_nomme_l_espace_ouvert()
    {
        Assert.Contains("<span>Conseiller</span>", await LireAsync(usine, RolesApi.Administrateur, "/"));
        Assert.Contains("<span>Administration</span>", await LireAsync(usine, RolesApi.Administrateur, "/Administration/TableauDeBord"));
    }

    [Fact]
    public async Task Les_notifications_disent_ce_qui_attend_et_menent_a_l_ecran()
    {
        var html = await LireAsync(usine, RolesApi.Comptable, "/Notifications");
        Assert.Matches(@"\d+ transactions? attend(ent)? une décision", html);
        Assert.Matches(@"href=""/Comptabilite/TransactionsEnAttente"" class=""tk", html);
        Assert.Contains("ib-point", html); // la cloche porte un point
    }

    [Fact]
    public async Task Sans_rien_a_traiter_les_notifications_le_disent_et_la_cloche_n_a_pas_de_point()
    {
        var html = await LireAsync(usine, RolesApi.RH, "/Notifications");
        Assert.Contains("Rien à traiter", html);
        Assert.DoesNotContain("ib-point", html);
    }

    [Fact]
    public async Task Une_panne_de_l_api_n_est_pas_presentee_comme_rien_a_traiter()
    {
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s =>
        {
            s.RemoveAll<ITransactionsEnAttenteApi>();
            s.AddTransient<ITransactionsEnAttenteApi>(_ => throw new ApiCoreException(null, "panne simulée"));
        });
        var html = await LireAsync(u, RolesApi.Comptable, "/Notifications");
        Assert.Contains("Liste incomplète", html);
        Assert.Contains("Transactions en attente", html);
        Assert.DoesNotContain("Rien à traiter", html);
    }

    [Fact]
    public async Task Sans_donnees_de_demonstration_le_back_office_demarre_sans_l_ecran_des_rapprochements()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Factices:Rapprochements"] = "false";

        var html = await LireAsync(u, RolesApi.Comptable, "/Comptabilite/TransactionsEnAttente");

        Assert.DoesNotContain("Rapprochements", html);
        Assert.Equal(HttpStatusCode.NotFound, (await u.Client(RolesApi.Comptable).GetAsync("/Comptabilite/Rapprochements")).StatusCode);
        Assert.Contains("/Comptabilite/Rapprochements", await LireAsync(usine, RolesApi.Comptable, "/Aide")); // présent avec elles
    }
}
