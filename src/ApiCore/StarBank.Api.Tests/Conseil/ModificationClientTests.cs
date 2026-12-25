using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>
/// PUT api/clients/{id} : identité, conseiller et état seulement, avec motif. Les coordonnées ont leur propre route, qui contrôle
/// les doublons ; un client inactif n'obtient aucun accès en ligne.
/// </summary>
public class ModificationClientTests
{
    private const string Motif = "Correction demandée par le client en agence.";

    private static HttpContent Modification(
        Guid? conseiller, string? prenom = "Élodie", string? actif = "true", string motif = Motif, string complement = "") =>
        UsineApi.Xml("<ModificationClient><Nom> Dossou-Yovo </Nom>"
            + (prenom is null ? "" : $"<Prenom>{prenom}</Prenom>") + complement
            + (conseiller is null ? "" : $"<ConseillerId>{conseiller}</ConseillerId>")
            + (actif is null ? "" : $"<Actif>{actif}</Actif>") + $"<Motif>{motif}</Motif></ModificationClient>");

    private static HttpContent Coordonnees(string telephone, string email) =>
        UsineApi.Xml($"<ModificationCoordonnees><Telephone>{telephone}</Telephone><Email>{email}</Email><Adresse>Cotonou</Adresse><Motif>{Motif}</Motif></ModificationCoordonnees>");

    private static Task<Client> LireAsync(ContexteConseil c, Guid id) =>
        c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == id));

    private static Task DesactiverAsync(ContexteConseil c, Guid id) =>
        c.Usine.BaseAsync(async db => { (await db.Clients.SingleAsync(x => x.Id == id)).Actif = false; return await db.SaveChangesAsync(); });

    [Fact]
    public async Task La_modification_inscrit_son_motif_comme_action_sensible_et_ne_touche_pas_aux_coordonnees()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: "elodie@test.bj", telephone: "+229 01 97 45 45 12");

        var r = await c.ConseilA.PutAsync($"api/clients/{client.Id}",
            Modification(c.A.Id, complement: "<Email>pirate@test.bj</Email><Telephone>+229 01 00 00 00 00</Telephone>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var enBase = await LireAsync(c, client.Id);
        Assert.Equal("Dossou-Yovo", enBase.Nom);
        Assert.Equal("elodie@test.bj", enBase.Email);
        Assert.Equal("+229 01 97 45 45 12", enBase.Telephone);
        Assert.Empty(await c.CourrielsPartisAsync());
        var audit = (await c.JournalAsync()).Single(l => l.Action == "PUT api/clients/{id:guid}");
        Assert.True(audit.Sensible);
        Assert.Equal(Motif, audit.Motif);
        Assert.Equal(client.Id, audit.ClientId);
    }

    [Fact]
    public async Task L_etat_et_le_motif_sont_obligatoires()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        await DesactiverAsync(c, client.Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.PutAsync($"api/clients/{client.Id}", Modification(c.A.Id, actif: null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.PutAsync($"api/clients/{client.Id}", Modification(c.A.Id, motif: "court"))).StatusCode);

        Assert.False((await LireAsync(c, client.Id)).Actif); // un état omis ne réactive pas le client
    }

    [Fact]
    public async Task Le_prenom_n_est_obligatoire_que_pour_un_particulier()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (particulier, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var (societe, _) = await c.AjouterClientAsync(c.A, "", "Sarl Bénin", TypeClient.Professionnel, typeCompte: TypeCompte.Professionnel);

        var refus = await OutilsGuichet.RefusAsync(await c.ConseilA.PutAsync($"api/clients/{particulier.Id}", Modification(c.A.Id, prenom: null)));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "PrenomRequis"), (refus.Statut, refus.Code));
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PutAsync($"api/clients/{societe.Id}", Modification(c.A.Id, prenom: null))).StatusCode);
    }

    [Theory]
    [InlineData("+229 01 97 11 11 11", "nouvelle@test.bj", "téléphone")]
    [InlineData("+229 01 66 00 00 00", "AWA@test.bj", "e-mail")]
    public async Task Les_coordonnees_d_un_autre_client_sont_refusees_comme_a_la_creation(string telephone, string email, string champ)
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: "elodie@test.bj");
        await c.AjouterClientAsync(c.B, "Awa", "Houénou", telephone: "+229 01 97 11 11 11", email: "awa@test.bj");

        var r = await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees", Coordonnees(telephone, email));

        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var xml = await UsineApi.LireXmlAsync(r);
        Assert.Equal("Doublon", UsineApi.Valeur(xml, "code"));
        Assert.Equal(champ, UsineApi.Valeur(xml, "champ"));
        Assert.DoesNotContain("Houénou", xml.ToString()); // client d'un autre portefeuille : son nom n'est pas révélé
        Assert.Equal("elodie@test.bj", (await LireAsync(c, client.Id)).Email);
    }

    [Fact]
    public async Task Un_client_desactive_apres_sa_demande_n_obtient_pas_d_acces_en_ligne()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", piece: "AB123456");
        var demande = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync($"api/clients/{client.Id}/demandes-acces", null), HttpStatusCode.Created);
        await DesactiverAsync(c, client.Id);

        var refus = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(
            $"api/demandes-acces/{demande.Element("Id")!.Value}/activation", ContexteConseil.Decision()));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ClientInactif"), (refus.Statut, refus.Code));
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.AccesEnLigne.CountAsync()));
        Assert.Empty(await c.CourrielsPartisAsync());
    }
}
