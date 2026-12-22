using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;

namespace StarBank.Api.Tests.Conseil;

/// <summary>
/// POST api/transactions (virements seulement, conseiller et administrateur) et GET api/transactions/{id} :
/// un conseiller est limité aux comptes de son portefeuille.
/// </summary>
public class TransactionsPorteeTests
{
    private static HttpContent Saisie(Compte source, Compte destination) =>
        UsineApi.Xml("<NouvelleTransaction>"
            + "<Type>Virement</Type><Montant>1000</Montant><Libelle>Test</Libelle>"
            + $"<CompteSourceId>{source.Id}</CompteSourceId><CompteDestinationId>{destination.Id}</CompteDestinationId>"
            + "</NouvelleTransaction>");

    private static HttpContent SaisieEspeces(Compte source, string type) =>
        UsineApi.Xml("<NouvelleTransaction>"
            + $"<Type>{type}</Type><Montant>1000</Montant><Libelle>Test</Libelle><CompteSourceId>{source.Id}</CompteSourceId>"
            + "</NouvelleTransaction>");

    private static async Task<int> NombreTransactionsAsync(ContexteConseil c) =>
        await c.Usine.BaseAsync(db => db.Transactions.CountAsync());

    [Fact]
    public async Task Un_conseiller_saisit_sur_un_compte_de_son_portefeuille_et_pas_ailleurs()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, mien) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 500_000m);
        var (_, sans) = await c.AjouterClientAsync(null, "Sans", "Conseiller", solde: 500_000m);

        Assert.Equal(HttpStatusCode.Created, (await c.ConseilA.PostAsync("api/transactions", Saisie(mien, autre))).StatusCode);
        Assert.Equal(1, await NombreTransactionsAsync(c));

        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync("api/transactions", Saisie(autre, mien))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync("api/transactions", Saisie(sans, mien))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync("api/transactions", Saisie(autre, sans))).StatusCode);
        Assert.Equal(1, await NombreTransactionsAsync(c)); // rien d'enregistré hors portefeuille
    }

    [Fact]
    public async Task Un_virement_part_d_un_compte_du_portefeuille_et_jamais_d_un_compte_d_un_autre_portefeuille()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, mien) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 500_000m);

        // Vers un bénéficiaire hors portefeuille : permis.
        Assert.Equal(HttpStatusCode.Created, (await c.ConseilA.PostAsync("api/transactions", Saisie(mien, autre))).StatusCode);
        // Débiter le compte d'un autre portefeuille vers son propre client : refusé comme un compte inconnu.
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync("api/transactions", Saisie(autre, mien))).StatusCode);
        Assert.Equal(1, await NombreTransactionsAsync(c));
    }

    [Theory]
    [InlineData("Depot")]
    [InlineData("Retrait")]
    public async Task Un_depot_ou_un_retrait_est_refuse_ici_car_les_especes_passent_par_le_guichet(string type)
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, mien) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);

        foreach (var client in new[] { c.ConseilA, c.AdminHttp })
        {
            var reponse = await client.PostAsync("api/transactions", SaisieEspeces(mien, type));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, reponse.StatusCode);
            Assert.Equal("VirementSeulement", UsineApi.Valeur(await UsineApi.LireXmlAsync(reponse), "code"));
        }
        Assert.Equal(0, await NombreTransactionsAsync(c));
    }

    [Fact]
    public async Task Le_guichetier_et_le_comptable_ne_saisissent_pas_de_virement()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 500_000m);
        var (_, sans) = await c.AjouterClientAsync(null, "Sans", "Conseiller", solde: 500_000m);

        Assert.Equal(HttpStatusCode.Forbidden, (await c.Guichet.PostAsync("api/transactions", Saisie(autre, sans))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Compta.PostAsync("api/transactions", Saisie(autre, sans))).StatusCode);
        Assert.Equal(0, await NombreTransactionsAsync(c));
    }

    [Fact]
    public async Task Un_conseiller_ne_lit_que_les_transactions_dont_un_compte_est_de_son_portefeuille()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, mien) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 500_000m);
        var (_, sans) = await c.AjouterClientAsync(null, "Sans", "Conseiller", solde: 500_000m);
        var (_, sansBis) = await c.AjouterClientAsync(null, "Autre", "Inconnu", solde: 500_000m);

        var propre = await UsineApi.LireXmlAsync(await c.ConseilA.PostAsync("api/transactions", Saisie(mien, sans)));
        var entrant = await UsineApi.LireXmlAsync(await c.ConseilB.PostAsync("api/transactions", Saisie(autre, mien))); // saisi par B
        var etranger = await UsineApi.LireXmlAsync(await c.ConseilB.PostAsync("api/transactions", Saisie(autre, sans)));
        var neutre = await UsineApi.LireXmlAsync(await c.AdminHttp.PostAsync("api/transactions", Saisie(sans, sansBis)));

        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.GetAsync($"api/transactions/{UsineApi.Valeur(propre, "Id")}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.GetAsync($"api/transactions/{UsineApi.Valeur(entrant, "Id")}")).StatusCode); // compte destination
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.GetAsync($"api/transactions/{UsineApi.Valeur(etranger, "Id")}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.GetAsync($"api/transactions/{UsineApi.Valeur(neutre, "Id")}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.GetAsync($"api/transactions/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Guichetier_comptable_et_administrateur_gardent_toute_la_clientele()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 500_000m);
        var (_, sans) = await c.AjouterClientAsync(null, "Sans", "Conseiller", solde: 500_000m);

        var parAdmin = await c.AdminHttp.PostAsync("api/transactions", Saisie(autre, sans));

        Assert.Equal(HttpStatusCode.Created, parAdmin.StatusCode);
        var id = UsineApi.Valeur(await UsineApi.LireXmlAsync(parAdmin), "Id");
        Assert.Equal(HttpStatusCode.OK, (await c.Guichet.GetAsync($"api/transactions/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Compta.GetAsync($"api/transactions/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.AdminHttp.GetAsync($"api/transactions/{id}")).StatusCode);
    }
}
