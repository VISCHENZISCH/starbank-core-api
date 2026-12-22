using System.Net;
using StarBank.Api.Tests.Infrastructure;

namespace StarBank.Api.Tests.Conseil;

/// <summary>GET api/clients : une page à la fois, jamais toute la clientèle en un appel.</summary>
public class ListeClientsTests
{
    [Fact]
    public async Task La_liste_est_paginee_avec_le_total_en_attributs()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        await c.AjouterClientAsync(c.B, "Koffi", "Zinsou");

        var page1 = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/clients?page=1&taille=2"));
        var page2 = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/clients?page=2&taille=2"));

        Assert.Equal(("3", "1", "2"), ((string?)page1.Attribute("Total"), (string?)page1.Attribute("Page"), (string?)page1.Attribute("Taille")));
        Assert.Equal(["Dossou", "Houénou"], page1.Elements("Client").Select(e => UsineApi.Valeur(e, "Nom")));
        Assert.Equal(["Zinsou"], page2.Elements("Client").Select(e => UsineApi.Valeur(e, "Nom")));
    }

    [Fact]
    public async Task Le_total_d_un_conseiller_ne_compte_que_son_portefeuille()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        await c.AjouterClientAsync(c.B, "Koffi", "Zinsou");

        var liste = await UsineApi.LireXmlAsync(await c.ConseilA.GetAsync("api/clients"));

        Assert.Equal("1", (string?)liste.Attribute("Total"));
        Assert.Equal("50", (string?)liste.Attribute("Taille")); // taille par défaut
    }

    [Theory]
    [InlineData("taille=0")]
    [InlineData("taille=201")]
    [InlineData("page=0")]
    public async Task Une_page_ou_une_taille_hors_bornes_donne_400(string requete)
    {
        await using var c = await ContexteConseil.CreerAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Guichet.GetAsync("api/clients?" + requete)).StatusCode);
    }
}
