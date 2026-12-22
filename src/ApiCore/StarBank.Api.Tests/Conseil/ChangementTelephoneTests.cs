using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Clients;
using StarBank.Application.Conseil;
using StarBank.Domain.Entities;

namespace StarBank.Api.Tests.Conseil;

/// <summary>
/// Changement du téléphone d'un client : l'ancien numéro est averti, et aucun code d'accès en ligne ne part vers le
/// nouveau pendant 24 h. Un employé qui met son propre numéro sur le dossier d'un client n'obtient donc pas aussitôt l'accès.
/// </summary>
public class ChangementTelephoneTests
{
    private const string Ancien = "+229 01 97 45 45 12";
    private const string Nouveau = "+229 01 66 77 88 99";

    private static HttpContent Coordonnees(string telephone, Client client) =>
        UsineApi.Xml($"<ModificationCoordonnees><Telephone>{telephone}</Telephone><Email>{client.Email}</Email>"
                     + $"<Adresse>{client.Adresse}</Adresse><Motif>Le client a changé de numéro de téléphone.</Motif></ModificationCoordonnees>");

    private static async Task ChangerTelephoneAsync(ContexteConseil c, Client client, string telephone = Nouveau) =>
        Assert.Equal(HttpStatusCode.OK,
            (await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees", Coordonnees(telephone, client))).StatusCode);

    /// <summary>Le changement date d'au moins 24 h (avancer l'horloge ferait expirer le jeton de 8 h).</summary>
    private static Task VieillirChangementAsync(ContexteConseil c, Client client) =>
        c.Usine.BaseAsync(async db =>
        {
            var enBase = await db.Clients.SingleAsync(x => x.Id == client.Id);
            enBase.TelephoneModifieLe = c.Maintenant - ConseilService.DelaiCodeApresChangementTelephone;
            return await db.SaveChangesAsync();
        });

    [Fact]
    public async Task L_ancien_numero_est_averti_du_changement_et_le_nouveau_ne_recoit_rien()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: Ancien);

        await ChangerTelephoneAsync(c, client);

        var (telephone, message) = Assert.Single(c.Sms.Envoyes);
        Assert.Equal(Ancien, telephone);
        Assert.Equal(ClientService.MessageAlerteTelephone, message);
        var enBase = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == client.Id));
        Assert.Equal(c.Maintenant, enBase.TelephoneModifieLe);
    }

    [Fact]
    public async Task Le_meme_numero_autrement_ecrit_n_est_pas_un_changement()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: Ancien);

        var r = await c.ConseilA.PutAsync($"api/clients/{client.Id}/coordonnees", UsineApi.Xml(
            $"<ModificationCoordonnees><Telephone>+229 0197 4545 12</Telephone><Email>{client.Email}</Email>"
            + "<Adresse>Porto-Novo, Ouando</Adresse><Motif>Le client a déménagé à Porto-Novo.</Motif></ModificationCoordonnees>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Empty(c.Sms.Envoyes);
        Assert.Null((await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == client.Id))).TelephoneModifieLe);
    }

    [Fact]
    public async Task Sans_ancien_numero_il_n_y_a_personne_a_avertir()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: "");

        await ChangerTelephoneAsync(c, client);

        Assert.Empty(c.Sms.Envoyes);
    }

    [Fact]
    public async Task La_modification_complete_du_client_avertit_aussi_l_ancien_numero()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: Ancien);

        var r = await c.ConseilA.PutAsync($"api/clients/{client.Id}", UsineApi.Xml(
            $"<ModificationClient><Nom>Dossou</Nom><Prenom>Élodie</Prenom><Telephone>{Nouveau}</Telephone>"
            + $"<ConseillerId>{c.A.Id}</ConseillerId><Actif>true</Actif></ModificationClient>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(Ancien, Assert.Single(c.Sms.Envoyes).Telephone);
    }

    [Fact]
    public async Task Aucun_nouveau_code_dans_les_24_h_qui_suivent_le_changement()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: Ancien);
        await c.AjouterAccesAsync(client);
        await ChangerTelephoneAsync(c, client);
        c.Sms.Envoyes.Clear();

        var refus = await OutilsGuichet.RefusAsync(
            await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/nouveau-code", null));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, ConseilService.CodeTelephoneRecent), (refus.Statut, refus.Code));
        Assert.Contains("L'ancien numéro a été averti du changement.", refus.Detail);
        Assert.Empty(c.Sms.Envoyes);

        // L'administrateur non plus ne passe outre.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await c.AdminHttp.PostAsync($"api/clients/{client.Id}/acces-en-ligne/nouveau-code", null)).StatusCode);

        await VieillirChangementAsync(c, client);
        Assert.Equal(HttpStatusCode.OK,
            (await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/nouveau-code", null)).StatusCode);
        Assert.Equal(Nouveau, Assert.Single(c.Sms.Envoyes).Telephone);
    }

    [Fact]
    public async Task Une_demande_ne_s_active_pas_dans_les_24_h_qui_suivent_le_changement()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", telephone: Ancien);
        var demande = await c.AjouterDemandeAsync(client);
        await ChangerTelephoneAsync(c, client);
        c.Sms.Envoyes.Clear();
        var decision = ContexteConseil.Decision("Identité vérifiée, pièce contrôlée en agence.");

        var refus = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/activation", decision));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, ConseilService.CodeTelephoneRecent), (refus.Statut, refus.Code));
        Assert.Empty(c.Sms.Envoyes);
        Assert.Empty(await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().ToListAsync()));

        await VieillirChangementAsync(c, client);
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/activation",
            ContexteConseil.Decision("Identité vérifiée, pièce contrôlée en agence."))).StatusCode);
        Assert.Equal(Nouveau, Assert.Single(c.Sms.Envoyes).Telephone);
    }
}
