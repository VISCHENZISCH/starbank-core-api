using System.Net;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Administration;

public class ConnexionsTests
{
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static ConnexionsEmployes Donnees(params EchecParLogin[] vises) => new(
        Enumerable.Range(20, 7).Select(j => new ConnexionsJour(new DateOnly(2026, 12, j), 20, j == 26 ? 40 : 0, 0)).ToList(), vises);

    private static async Task<string> PageAsync(string? etat = null)
    {
        await using var u = new UsineBackOffice();
        if (etat is not null) u.Configuration["ApiCore:Demo:EtatClients"] = etat;
        var r = await u.Client(RolesApi.Administrateur).GetAsync(LiensAdministration.Connexions);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task La_page_montre_sept_jours_et_les_comptes_vises()
    {
        var html = await PageAsync();
        Assert.Equal(7, html.Split("role=\"listitem\"").Length - 1);
        Assert.Contains("/Administration/Journal?filtre=refus&q=compta.02", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Theory]
    [InlineData("vide", "Aucune connexion")]
    [InlineData("erreur", "Impossible de lire les connexions")]
    public async Task Sans_connexion_et_panne(string etat, string attendu) => Assert.Contains(attendu, await PageAsync(etat));

    [Fact]
    public void Les_deux_series_ont_la_meme_echelle()
    {
        var vue = VueConnexions.Depuis(Donnees(), Maintenant);
        Assert.Equal("40", vue.Graduations[0]);
        Assert.Equal((50, 100), (vue.Jours[^1].NiveauReussies, vue.Jours[^1].NiveauRefusees));
        Assert.Equal("Aujourd'hui", vue.Jours[^1].Libelle);
    }

    /// <summary>Un identifiant inconnu peut être l'adresse d'un client : masqué, et jamais mis dans une adresse de page.</summary>
    [Fact]
    public void Un_identifiant_inconnu_est_masque_et_sans_lien()
    {
        var vue = VueConnexions.Depuis(Donnees(new EchecParLogin("a.houenou@mail.bj", false, 3, Maintenant), new EchecParLogin("rh.01", true, 1, Maintenant)), Maintenant);
        Assert.DoesNotContain("houenou", vue.Comptes[0].Login);
        Assert.Null(vue.Comptes[0].HrefJournal);
        Assert.NotNull(vue.Comptes[1].HrefJournal);
    }
}
