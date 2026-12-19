using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;

namespace StarBank.Api.Tests.Conseil;

/// <summary>Blocage et déblocage d'un compte : motif obligatoire inscrit à l'audit, 409 SansEffet, portée du portefeuille.</summary>
public class BlocageCompteTests
{
    private static string Route(Guid compteId, string action) => $"api/comptes/{compteId}/{action}";

    [Fact]
    public async Task Bloquer_puis_debloquer_change_le_compte_et_inscrit_motif_client_et_sensible_au_journal()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 20_000m);

        var bloque = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision("Soupçon de fraude signalé par le client.")));
        Assert.Equal("true", bloque.Element("Bloque")!.Value);
        Assert.True((await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync())).Bloque);

        var debloque = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync(Route(compte.Id, "debloquer"), ContexteConseil.Decision("Vérifications terminées, compte rouvert.")));
        Assert.Equal("false", debloque.Element("Bloque")!.Value);
        Assert.False((await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync())).Bloque);

        var lignes = (await c.JournalAsync()).Where(l => l.Action.StartsWith("POST api/comptes/{id:guid}/")).ToList();
        Assert.Equal(["Blocage d'un compte", "Déblocage d'un compte"], lignes.Select(l => l.Libelle).ToArray());
        Assert.All(lignes, l => { Assert.True(l.Sensible); Assert.Equal(client.Id, l.ClientId); Assert.Equal(c.A.Id, l.EmployeId); });
        Assert.Equal("Soupçon de fraude signalé par le client.", lignes[0].Motif);
        Assert.Equal("Vérifications terminées, compte rouvert.", lignes[1].Motif);
    }

    [Fact]
    public async Task Une_action_sans_effet_donne_409_SansEffet_mais_reste_inscrite_au_client()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");

        var dejaDebloque = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Route(compte.Id, "debloquer"), ContexteConseil.Decision()));
        Assert.Equal((HttpStatusCode.Conflict, "SansEffet"), (dejaDebloque.Statut, dejaDebloque.Code));

        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision())).StatusCode);
        var dejaBloque = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision()));
        Assert.Equal((HttpStatusCode.Conflict, "SansEffet"), (dejaBloque.Statut, dejaBloque.Code));
        Assert.Contains("déjà bloqué", dejaBloque.Detail);

        var refus = (await c.JournalAsync()).Where(l => l.Resultat == "409").ToList();
        Assert.Equal(2, refus.Count);
        Assert.All(refus, l => Assert.Equal(client.Id, l.ClientId));
    }

    [Theory]
    [InlineData("trop court")]
    [InlineData("")]
    public async Task Le_motif_est_obligatoire_de_20_a_500_caracteres(string motif)
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");

        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision(motif))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision(new string('x', 501)))).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await c.ConseilA.PostAsync(Route(compte.Id, "bloquer"), null)).StatusCode); // sans corps : pas de motif
        Assert.False((await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync())).Bloque);
    }

    [Fact]
    public async Task La_portee_du_portefeuille_et_le_role_sont_respectes()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");

        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync(Route(Guid.NewGuid(), "bloquer"), ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Guichet.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Compta.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision())).StatusCode);
        Assert.False((await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync())).Bloque);
        Assert.Equal(HttpStatusCode.OK, (await c.AdminHttp.PostAsync(Route(compte.Id, "bloquer"), ContexteConseil.Decision())).StatusCode);
    }

    [Fact]
    public async Task La_fiche_et_le_detail_exposent_l_identifiant_du_compte()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");

        var fiche = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync($"api/conseillers/{c.A.Id}/clients/{client.Id}"));
        Assert.Equal(compte.Id.ToString(), fiche.Element("Comptes")!.Elements().Single().Element("Id")!.Value);

        var detail = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync($"api/conseillers/{c.A.Id}/comptes/{compte.NumeroCompte}"));
        Assert.Equal(compte.Id.ToString(), detail.Element("Compte")!.Element("Id")!.Value);

        var liste = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync($"api/conseillers/{c.A.Id}/comptes"));
        Assert.Equal(compte.Id.ToString(), liste.Element("Comptes")!.Elements().Single().Element("Id")!.Value);
    }
}
