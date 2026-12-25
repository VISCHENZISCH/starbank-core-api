using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>Actions sur l'accès en ligne : gel, réactivation, nouveau code, demandes (création, activation, refus).</summary>
public class AccesEnLigneTests
{
    private static string Acces(Guid clientId, string action) => $"api/clients/{clientId}/acces-en-ligne/{action}";

    // ---------- Gel et réactivation ----------

    [Fact]
    public async Task Geler_puis_reactiver_change_l_etat_inscrit_motif_et_sensible_au_journal()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        await c.AjouterAccesAsync(client);

        var gel = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync(Acces(client.Id, "gel"), ContexteConseil.Decision("Perte du téléphone signalée au guichet.")));
        Assert.Equal("Gele", gel.Element("Etat")!.Value);
        Assert.Equal(EtatAcces.Gele, (await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync())).Etat);

        var reactive = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync(Acces(client.Id, "reactivation"), ContexteConseil.Decision("Téléphone retrouvé, identité revérifiée.")));
        Assert.Equal("Actif", reactive.Element("Etat")!.Value);

        var lignes = (await c.JournalAsync()).Where(l => l.Action.StartsWith("POST api/clients")).ToList();
        Assert.Equal(["Gel de l'accès en ligne d'un client", "Réactivation de l'accès en ligne d'un client"], lignes.Select(l => l.Libelle).ToArray());
        Assert.All(lignes, l => { Assert.True(l.Sensible); Assert.Equal(client.Id, l.ClientId); Assert.Equal(c.A.Id, l.EmployeId); });
        Assert.Equal("Perte du téléphone signalée au guichet.", lignes[0].Motif);
    }

    [Theory]
    [InlineData("")]
    [InlineData("trop court")]
    public async Task Le_motif_est_obligatoire_pour_geler(string motif)
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        await c.AjouterAccesAsync(client);

        var reponse = await c.ConseilA.PostAsync(Acces(client.Id, "gel"), ContexteConseil.Decision(motif));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        Assert.Equal(EtatAcces.Actif, (await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync())).Etat);
    }

    [Fact]
    public async Task Geler_deux_fois_ou_sans_acces_est_un_409_avec_code_et_hors_portefeuille_un_404()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var (sansAcces, _) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou");
        var (etranger, _) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        await c.AjouterAccesAsync(client);
        await c.AjouterAccesAsync(etranger);

        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PostAsync(Acces(client.Id, "gel"), ContexteConseil.Decision())).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "AccesDejaGele"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Acces(client.Id, "gel"), ContexteConseil.Decision()))));
        Assert.Equal((HttpStatusCode.Conflict, "AccesInexistant"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Acces(sansAcces.Id, "gel"), ContexteConseil.Decision()))));
        Assert.Equal((HttpStatusCode.Conflict, "AccesInexistant"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Acces(sansAcces.Id, "reactivation"), ContexteConseil.Decision()))));
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync(Acces(etranger.Id, "gel"), ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync(Acces(Guid.NewGuid(), "reactivation"), ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Guichet.PostAsync(Acces(client.Id, "gel"), ContexteConseil.Decision())).StatusCode);

        // Réactiver un accès déjà actif.
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PostAsync(Acces(client.Id, "reactivation"), ContexteConseil.Decision())).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "AccesDejaActif"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Acces(client.Id, "reactivation"), ContexteConseil.Decision()))));
        // L'accès de l'autre portefeuille n'a pas bougé ; l'administrateur peut agir sur tous.
        Assert.Equal(EtatAcces.Actif, (await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync(a => a.ClientId == etranger.Id))).Etat);
        Assert.Equal(HttpStatusCode.OK, (await c.AdminHttp.PostAsync(Acces(etranger.Id, "gel"), ContexteConseil.Decision())).StatusCode);
    }

    private static (HttpStatusCode, string?) Reduit((HttpStatusCode Statut, string? Code, string? Detail) r) => (r.Statut, r.Code);

    // ---------- Nouveau code ----------

    [Fact]
    public async Task Un_nouveau_code_part_par_e_mail_et_n_est_stocke_ni_journalise_en_clair()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: "elodie.dossou@test.bj");
        await c.AjouterAccesAsync(client);

        var reponse = await c.ConseilA.PostAsync(Acces(client.Id, "nouveau-code"), null);
        var xml = await ContexteConseil.XmlAsync(reponse);

        var (adresse, sujet, message) = Assert.Single(await c.CourrielsPartisAsync());
        var code = c.Courriels.DernierCode();
        Assert.Equal(6, code.Length);
        Assert.Equal("elodie.dossou@test.bj", adresse);
        Assert.DoesNotContain(code, sujet);
        Assert.DoesNotContain(code, await reponse.Content.ReadAsStringAsync());
        Assert.Equal("e****@test.bj", xml.Element("Courriel")!.Value);
        var acces = await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync());
        Assert.NotEqual("ancienne-empreinte", acces.CodeEmpreinte); // l'ancien code est remplacé
        Assert.DoesNotContain(code, acces.CodeEmpreinte);
        Assert.NotNull(acces.CodeEnvoyeLe);
        Assert.DoesNotContain(code, string.Join(' ', (await c.JournalAsync()).Select(l => l.Ressource + l.Action + l.Motif + l.Recherche)));

        // Un second code est différent et remplace le premier.
        var premiereEmpreinte = acces.CodeEmpreinte;
        await c.ConseilA.PostAsync(Acces(client.Id, "nouveau-code"), null);
        Assert.Null((await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync())).CodeEmpreinte); // l'ancien ne vaut plus rien
        await c.CourrielsPartisAsync();
        Assert.NotEqual(premiereEmpreinte, (await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync())).CodeEmpreinte);
        Assert.Equal(2, (await c.CourrielsPartisAsync()).Count);
        var journal = (await c.JournalAsync()).Where(l => l.Action.EndsWith("nouveau-code")).ToList();
        Assert.All(journal, l => Assert.True(l.Sensible));
        _ = message;
    }

    [Fact]
    public async Task Pas_de_nouveau_code_pour_un_acces_gele_ou_absent_ni_hors_portefeuille()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (gele, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var (sans, _) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou");
        var (etranger, _) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        await c.AjouterAccesAsync(gele, EtatAcces.Gele);
        await c.AjouterAccesAsync(etranger);

        Assert.Equal((HttpStatusCode.Conflict, "AccesNonActif"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Acces(gele.Id, "nouveau-code"), null))));
        Assert.Equal((HttpStatusCode.Conflict, "AccesNonActif"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync(Acces(sans.Id, "nouveau-code"), null))));
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync(Acces(etranger.Id, "nouveau-code"), null)).StatusCode);
        Assert.Empty(await c.CourrielsPartisAsync());
    }

    // ---------- Demandes ----------

    [Fact]
    public async Task Une_demande_peut_etre_creee_en_agence_une_seule_fois_et_pas_si_l_acces_existe()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (verifie, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", piece: "AB123456");
        var (avecAcces, _) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou");
        var (etranger, _) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        await c.AjouterAccesAsync(avecAcces);

        var reponse = await c.ConseilA.PostAsync($"api/clients/{verifie.Id}/demandes-acces", null);
        var xml = await ContexteConseil.XmlAsync(reponse, HttpStatusCode.Created);
        Assert.Equal("Agence", xml.Element("Canal")!.Value);
        Assert.Equal("true", xml.Element("IdentiteVerifiee")!.Value);
        Assert.Equal("EnAttente", xml.Element("Statut")!.Value);

        Assert.Equal((HttpStatusCode.Conflict, "DemandeEnCours"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/clients/{verifie.Id}/demandes-acces", null))));
        Assert.Equal((HttpStatusCode.Conflict, "AccesExistant"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/clients/{avecAcces.Id}/demandes-acces", null))));
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync($"api/clients/{etranger.Id}/demandes-acces", null)).StatusCode);
        var nombre = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "demandes-acces/nombre")));
        Assert.Equal("1", nombre.Element("Nombre")!.Value);
    }

    [Fact]
    public async Task Activer_une_demande_cree_l_acces_envoie_le_code_et_ne_peut_se_faire_qu_une_fois()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var demande = await c.AjouterDemandeAsync(client);

        var reponse = await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/activation", ContexteConseil.Decision("Identité vérifiée, pièce contrôlée en agence."));
        var xml = await ContexteConseil.XmlAsync(reponse);

        Assert.Equal("Activee", xml.Element("Statut")!.Value);
        Assert.Equal(client.Id.ToString(), xml.Element("ClientId")!.Value);
        var acces = await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync());
        Assert.Equal(EtatAcces.Actif, acces.Etat);
        Assert.Equal(client.Id, acces.ClientId);
        Assert.Null(acces.CodeEmpreinte); // le code n'existe pas avant l'envoi
        await c.CourrielsPartisAsync();
        acces = await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync());
        var code = c.Courriels.DernierCode();
        Assert.Equal(6, code.Length);
        Assert.DoesNotContain(code, acces.CodeEmpreinte);
        var enBase = await c.Usine.BaseAsync(db => db.DemandesAcces.AsNoTracking().SingleAsync());
        Assert.Equal(StatutDemandeAcces.Activee, enBase.Statut);
        Assert.Equal(c.A.Id, enBase.TraiteeParId);
        Assert.Equal("Identité vérifiée, pièce contrôlée en agence.", enBase.Motif);
        Assert.Equal(client.Id, (await c.JournalAsync()).Single(l => l.Action.EndsWith("/activation")).ClientId);
        Assert.DoesNotContain(code, string.Join(' ', (await c.JournalAsync()).Select(l => l.Ressource + l.Motif + l.Recherche)));

        // Déjà traitée : distinguable, rien ne change, un seul e-mail.
        var encore = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/activation", ContexteConseil.Decision()));
        Assert.Equal((HttpStatusCode.Conflict, "DemandeDejaTraitee"), Reduit(encore));
        var refus = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/refus", ContexteConseil.Decision()));
        Assert.Equal((HttpStatusCode.Conflict, "DemandeDejaTraitee"), Reduit(refus));
        Assert.Single(await c.CourrielsPartisAsync());
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.AccesEnLigne.CountAsync()));
    }

    [Fact]
    public async Task Refuser_une_demande_ne_cree_pas_d_acces_et_n_envoie_pas_de_code()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var demande = await c.AjouterDemandeAsync(client);

        var xml = await ContexteConseil.XmlAsync(await c.ConseilA.PostAsync($"api/demandes-acces/{demande.Id}/refus", ContexteConseil.Decision("Pièce illisible, client invité à revenir.")));

        Assert.Equal("Refusee", xml.Element("Statut")!.Value);
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.AccesEnLigne.CountAsync()));
        Assert.Empty(await c.CourrielsPartisAsync());
        var ligne = (await c.JournalAsync()).Single(l => l.Action.EndsWith("/refus"));
        Assert.True(ligne.Sensible);
        Assert.Equal("Pièce illisible, client invité à revenir.", ligne.Motif);
    }

    [Fact]
    public async Task Une_demande_hors_portefeuille_est_introuvable_et_le_motif_et_l_adresse_e_mail_sont_controles()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (etranger, _) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        var (sansTel, _) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou", email: "");
        var (dejaAcces, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou");
        var demandeEtrangere = await c.AjouterDemandeAsync(etranger);
        var demandeSansTel = await c.AjouterDemandeAsync(sansTel);
        var demandeDouble = await c.AjouterDemandeAsync(dejaAcces);
        await c.AjouterAccesAsync(dejaAcces);

        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync($"api/demandes-acces/{demandeEtrangere.Id}/activation", ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.ConseilA.PostAsync($"api/demandes-acces/{Guid.NewGuid()}/refus", ContexteConseil.Decision())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.ConseilA.PostAsync($"api/demandes-acces/{demandeSansTel.Id}/refus", ContexteConseil.Decision("court"))).StatusCode);
        var refus = await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/demandes-acces/{demandeSansTel.Id}/activation", ContexteConseil.Decision()));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CourrielManquant"), Reduit(refus));
        Assert.Equal((HttpStatusCode.Conflict, "AccesExistant"), Reduit(await OutilsGuichet.RefusAsync(await c.ConseilA.PostAsync($"api/demandes-acces/{demandeDouble.Id}/activation", ContexteConseil.Decision()))));
        // L'administrateur traite n'importe quelle demande.
        Assert.Equal(HttpStatusCode.OK, (await c.AdminHttp.PostAsync($"api/demandes-acces/{demandeEtrangere.Id}/refus", ContexteConseil.Decision())).StatusCode);
        Assert.Equal(StatutDemandeAcces.EnAttente, (await c.Usine.BaseAsync(db => db.DemandesAcces.AsNoTracking().SingleAsync(d => d.Id == demandeSansTel.Id))).Statut);
    }
}
