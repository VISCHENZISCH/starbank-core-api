using System.Net;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>Un conseiller ne contourne pas son portefeuille par le guichet ; une page démesurée ne fait pas échouer l'API.</summary>
public class CloisonnementEtPaginationTests
{
    [Theory]
    [InlineData("api/guichet/comptes")]
    [InlineData("api/guichet/caisse")]
    public async Task Le_guichet_est_ferme_au_conseiller(string route)
    {
        await using var c = await ContexteConseil.CreerAsync();
        await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 500_000m);

        Assert.Equal(HttpStatusCode.Forbidden, (await c.ConseilA.GetAsync(route)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Guichet.GetAsync(route)).StatusCode);
    }

    [Fact]
    public async Task Une_page_demesuree_est_vide()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        await c.Usine.AjouterTransactionAsync(compte, c.Guichetier);
        var routes = new[]
        {
            "api/clients?page=2147483647&taille=200", $"api/comptes/{compte.Id}/transactions?page=2147483647&taille=200",
            "api/admin/transactions?page=2147483647&taille=200", "api/admin/comptes?page=2147483647&taille=200",
            "api/audit?page=2147483647&taille=500"
        };

        foreach (var route in routes)
        {
            var r = await c.AdminHttp.GetAsync(route);
            Assert.True(r.StatusCode == HttpStatusCode.OK, route);
            Assert.DoesNotContain((await UsineApi.LireXmlAsync(r)).Elements(),
                e => e.Name.LocalName is "Client" or "Transaction" or "Compte" or "EntreeAudit");
        }
    }

    [Fact]
    public async Task L_historique_d_un_compte_est_pagine_et_trace_au_client()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        for (var i = 0; i < 3; i++) await c.Usine.AjouterTransactionAsync(compte, c.Guichetier, saisieLe: c.Maintenant.AddMinutes(-i));

        var page = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync($"api/comptes/{compte.Id}/transactions?page=2&taille=2"));

        Assert.Equal("3", page.Attribute("Total")!.Value);
        Assert.Single(page.Elements("Transaction"));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.GetAsync($"api/comptes/{compte.Id}/transactions?taille=201")).StatusCode);
        Assert.Contains(await c.JournalAsync(), l => l.Action == "GET api/comptes/{id:guid}/transactions" && l.ClientId == client.Id);
    }

    [Fact]
    public async Task Un_professionnel_porte_sa_raison_sociale_sans_espace_en_tete_en_comptabilite()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, compte) = await c.AjouterClientAsync(c.A, "", "Sarl Bénin", TypeClient.Professionnel, 500_000m, TypeCompte.Professionnel);
        await c.Usine.AjouterTransactionAsync(compte, c.Guichetier);
        var decidee = await c.Usine.AjouterDecisionAsync(compte, c.Guichetier, c.Comptable, c.Maintenant);

        var attente = await ContexteConseil.XmlAsync(await c.Compta.GetAsync("api/transactions/en-attente"));
        var decision = await ContexteConseil.XmlAsync(await c.Compta.GetAsync($"api/transactions/{decidee.Id}/decision"));

        Assert.Equal("Sarl Bénin", attente.Descendants("Client").Single().Value);
        Assert.Equal("Sarl Bénin", decision.Element("Client")!.Value);
    }

    [Theory]
    [InlineData("<Type>Virement</Type><Montant>10.005</Montant>")]
    [InlineData("<Montant>1000</Montant>")]
    public async Task Un_virement_a_trois_decimales_ou_sans_type_est_refuse(string champs)
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);

        var r = await c.ConseilA.PostAsync("api/transactions", UsineApi.Xml(
            $"<NouvelleTransaction>{champs}<CompteSourceId>{compte.Id}</CompteSourceId></NouvelleTransaction>"));

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }
}
