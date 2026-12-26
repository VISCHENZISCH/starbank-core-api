using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Clients;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>api/admin/portefeuilles : l'administrateur donne les clients d'un conseiller à un autre.</summary>
public class PortefeuillesTests
{
    private const string Motif = "Départ du conseiller, clients repris par un collègue.";

    private static Task<HttpResponseMessage> DonnerAsync(HttpClient client, Guid? de, Guid vers) =>
        client.PostAsync("api/admin/portefeuilles/transfert", UsineApi.Xml("<TransfertPortefeuille>"
            + (de is null ? "" : $"<DeId>{de}</DeId>") + $"<VersId>{vers}</VersId><Motif>{Motif}</Motif></TransfertPortefeuille>"));

    [Fact]
    public async Task Tous_les_clients_passent_au_nouveau_conseiller_et_l_ancien_ne_les_voit_plus()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (awa, _) = await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        await c.AjouterClientAsync(c.A, "Koffi", "Adjovi");
        await c.AjouterClientAsync(c.B, "Élodie", "Dossou");
        var (sans, _) = await c.AjouterClientAsync(null, "Sans", "Conseiller");
        // L'ancien conseiller est parti : son compte est coupé, ses clients restent à donner.
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Employes.SingleAsync(e => e.Id == c.A.Id)).Actif = false;
            return await db.SaveChangesAsync();
        });

        var avant = await UsineApi.LireXmlAsync(await c.AdminHttp.GetAsync("api/admin/portefeuilles"));
        Assert.Equal("1", UsineApi.Valeur(avant, "SansConseiller"));
        var parti = avant.Elements("Portefeuille").Single(p => UsineApi.Valeur(p, "EmployeId") == c.A.Id.ToString());
        Assert.Equal(("false", "2"), (UsineApi.Valeur(parti, "Actif"), UsineApi.Valeur(parti, "Clients")));

        var r = await DonnerAsync(c.AdminHttp, c.A.Id, c.B.Id);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("2", UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "Clients"));
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilB.GetAsync($"api/clients/{awa.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilB.GetAsync($"api/clients/{sans.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await DonnerAsync(c.AdminHttp, null, c.B.Id)).StatusCode);
        var apres = await UsineApi.LireXmlAsync(await c.AdminHttp.GetAsync("api/admin/portefeuilles"));
        Assert.Equal("0", UsineApi.Valeur(apres, "SansConseiller"));
        Assert.DoesNotContain(apres.Elements("Portefeuille"), p => UsineApi.Valeur(p, "EmployeId") == c.A.Id.ToString());
        Assert.Contains(await c.Usine.BaseAsync(db => db.JournauxAudit.ToListAsync()),
            j => j.Action == "POST api/admin/portefeuilles/transfert" && j.Motif == Motif && j.Sensible && j.Ressource.Contains("clients=2"));
    }

    [Fact]
    public async Task Les_demandes_impossibles_sont_refusees()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        async Task<string?> Code(Guid? de, Guid vers) => (await OutilsGuichet.RefusAsync(await DonnerAsync(c.AdminHttp, de, vers))).Code;

        Assert.Equal(PortefeuilleService.CodeMemeConseiller, await Code(c.A.Id, c.A.Id));
        Assert.Equal(PortefeuilleService.CodeConseillerInvalide, await Code(c.A.Id, c.Guichetier.Id));
        Assert.Equal(PortefeuilleService.CodeSansClient, await Code(c.B.Id, c.A.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await DonnerAsync(c.AdminHttp, Guid.NewGuid(), c.A.Id)).StatusCode);
    }

    [Fact]
    public async Task Reserve_a_l_administrateur()
    {
        await using var c = await ContexteConseil.CreerAsync();
        foreach (var client in new[] { c.ConseilA, c.Guichet, c.Compta })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/admin/portefeuilles")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await DonnerAsync(client, c.A.Id, c.B.Id)).StatusCode);
        }
    }
}
