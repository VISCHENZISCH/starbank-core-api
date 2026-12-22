using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Clients;
using StarBank.Application.Conseil;
using StarBank.Domain.Entities;

namespace StarBank.Api.Tests.Conseil;

/// <summary>
/// Changement de l'adresse e-mail d'un client : l'ancienne adresse est avertie, et aucun code d'accès en ligne ne part vers la
/// nouvelle pendant 24 h. Un employé qui met sa propre adresse sur le dossier d'un client n'obtient donc pas aussitôt l'accès.
/// </summary>
public class ChangementCourrielTests
{
    private const string Ancienne = "elodie.dossou@test.bj";
    private const string Nouvelle = "elodie.d@exemple.bj";

    private static HttpContent Coordonnees(Client client, string email, string? telephone = null) =>
        UsineApi.Xml($"<ModificationCoordonnees><Telephone>{telephone ?? client.Telephone}</Telephone><Email>{email}</Email>"
                     + $"<Adresse>{client.Adresse}</Adresse><Motif>Le client a changé d'adresse e-mail.</Motif></ModificationCoordonnees>");

    private static async Task ChangerCourrielAsync(ContexteConseil c, Client client, string email = Nouvelle) =>
        Assert.Equal(HttpStatusCode.OK,
            (await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees", Coordonnees(client, email))).StatusCode);

    /// <summary>Le changement date d'au moins 24 h (avancer l'horloge ferait expirer le jeton de 8 h).</summary>
    private static Task VieillirChangementAsync(ContexteConseil c, Client client) =>
        c.Usine.BaseAsync(async db =>
        {
            var enBase = await db.Clients.SingleAsync(x => x.Id == client.Id);
            enBase.CourrielModifieLe = c.Maintenant - ConseilService.DelaiCodeApresChangementCourriel;
            return await db.SaveChangesAsync();
        });

    [Fact]
    public async Task L_ancienne_adresse_est_avertie_du_changement_et_la_nouvelle_ne_recoit_rien()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: Ancienne);

        await ChangerCourrielAsync(c, client);

        var (adresse, sujet, message) = Assert.Single(c.Courriels.Envoyes);
        Assert.Equal(Ancienne, adresse);
        Assert.Equal(ClientService.SujetAlerteCourriel, sujet);
        Assert.Equal(ClientService.MessageAlerteCourriel, message);
        var enBase = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == client.Id));
        Assert.Equal(Nouvelle, enBase.Email);
        Assert.Equal(c.Maintenant, enBase.CourrielModifieLe);
    }

    [Fact]
    public async Task La_meme_adresse_en_majuscules_n_est_pas_un_changement_et_le_telephone_ne_compte_plus()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: Ancienne);

        var r = await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees",
            Coordonnees(client, Ancienne.ToUpperInvariant(), telephone: "+229 01 66 77 88 99"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Empty(c.Courriels.Envoyes);
        Assert.Null((await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == client.Id))).CourrielModifieLe);
    }

    [Fact]
    public async Task Sans_ancienne_adresse_il_n_y_a_personne_a_avertir()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: "");

        await ChangerCourrielAsync(c, client);

        Assert.Empty(c.Courriels.Envoyes);
    }

    [Fact]
    public async Task La_modification_complete_du_client_avertit_aussi_l_ancienne_adresse()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: Ancienne);

        var r = await c.ConseilA.PutAsync($"api/clients/{client.Id}", UsineApi.Xml(
            $"<ModificationClient><Nom>Dossou</Nom><Prenom>Élodie</Prenom><Email>{Nouvelle}</Email>"
            + $"<ConseillerId>{c.A.Id}</ConseillerId><Actif>true</Actif></ModificationClient>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(Ancienne, Assert.Single(c.Courriels.Envoyes).Adresse);
    }

    [Fact]
    public async Task Un_echec_d_envoi_de_l_alerte_n_empeche_pas_la_modification()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: Ancienne);
        c.Courriels.EchouerAuProchainEnvoi = true;

        await ChangerCourrielAsync(c, client);

        var enBase = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == client.Id));
        Assert.Equal(Nouvelle, enBase.Email);
        Assert.NotNull(enBase.CourrielModifieLe);
    }

    [Fact]
    public async Task Aucun_nouveau_code_dans_les_24_h_qui_suivent_le_changement()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: Ancienne);
        await c.AjouterAccesAsync(client);
        await ChangerCourrielAsync(c, client);
        c.Courriels.Envoyes.Clear();

        var refus = await OutilsGuichet.RefusAsync(
            await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/nouveau-code", null));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, ConseilService.CodeCourrielRecent), (refus.Statut, refus.Code));
        Assert.Contains("L'ancienne adresse a été avertie du changement.", refus.Detail);
        Assert.Empty(c.Courriels.Envoyes);

        // L'administrateur ne passe pas outre non plus.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await c.AdminHttp.PostAsync($"api/clients/{client.Id}/acces-en-ligne/nouveau-code", null)).StatusCode);

        await VieillirChangementAsync(c, client);
        Assert.Equal(HttpStatusCode.OK,
            (await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/nouveau-code", null)).StatusCode);
        Assert.Equal(Nouvelle, Assert.Single(c.Courriels.Envoyes).Adresse);
    }

    [Fact]
    public async Task Une_demande_ne_s_active_pas_dans_les_24_h_qui_suivent_le_changement()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: Ancienne);
        var demande = await c.AjouterDemandeAsync(client);
        await ChangerCourrielAsync(c, client);
        c.Courriels.Envoyes.Clear();
        var decision = ContexteConseil.Decision("Identité vérifiée, pièce contrôlée en agence.");

        var refus = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/activation", decision));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, ConseilService.CodeCourrielRecent), (refus.Statut, refus.Code));
        Assert.Empty(c.Courriels.Envoyes);
        Assert.Empty(await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().ToListAsync()));

        await VieillirChangementAsync(c, client);
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/activation",
            ContexteConseil.Decision("Identité vérifiée, pièce contrôlée en agence."))).StatusCode);
        Assert.Equal(Nouvelle, Assert.Single(c.Courriels.Envoyes).Adresse);
    }
}
