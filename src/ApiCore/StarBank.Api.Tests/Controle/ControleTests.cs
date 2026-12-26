using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Application.Controle;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Tests.Controle;

/// <summary>Contrôle interne : un solde faux se voit, un écart de caisse s'explique, et rien d'autre n'est signalé.</summary>
public class ControleTests
{
    private const string Motif = "Billet de 10 000 F rendu en trop, client rappelé.";

    private static async Task<XElement> LireAsync(HttpClient client, string url = "api/controle")
    {
        var r = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await UsineApi.LireXmlAsync(r);
    }

    private static Task<HttpResponseMessage> ExpliquerAsync(HttpClient client, Guid caisse, string motif = Motif) =>
        client.PostAsync($"api/controle/caisses/{caisse}/explication", UsineApi.Xml($"<ExplicationEcart><Motif>{motif}</Motif></ExplicationEcart>"));

    private static Task<HttpResponseMessage> CloturerAsync(HttpClient client, Guid caisse, string champs = "<EspecesComptees>5000</EspecesComptees>") =>
        client.PostAsync($"api/controle/caisses/{caisse}/cloture", UsineApi.Xml($"<ClotureAbsent>{champs}<Motif>{Motif}</Motif></ClotureAbsent>"));

    private static async Task<bool> ControlerAsync(UsineApi usine)
    {
        await using var portee = usine.Services.CreateAsyncScope();
        return await portee.ServiceProvider.GetRequiredService<ControleService>().ControlerLeJourAsync(CancellationToken.None);
    }

    /// <summary>Caisse clôturée avec 5 000 F de fonds et <paramref name="comptees"/> dans le tiroir.</summary>
    private static Task<Guid> CaisseAsync(UsineApi usine, Employe guichetier, decimal? comptees, int joursAvant = 1) => usine.BaseAsync(async db =>
    {
        var le = usine.Horloge.GetUtcNow().UtcDateTime.AddDays(-joursAvant);
        var caisse = new Caisse { GuichetierId = guichetier.Id, Jour = DateOnly.FromDateTime(le), FondsOuverture = 5_000m, OuverteLe = le };
        if (comptees is { } c) caisse.Cloturer(c, 5_000m, le);
        db.Caisses.Add(caisse);
        await db.SaveChangesAsync();
        return caisse.Id;
    });

    /// <summary>Les vrais parcours : guichet, validation, rejet, virement validé. Aucun ne doit créer de faux écart.</summary>
    [Fact]
    public async Task Les_operations_normales_ne_creent_aucun_ecart()
    {
        await using var c = await ContexteGuichet.CreerAsync(solde: 0m);
        await c.OuvrirEtVerifierAsync();
        const string motif = OutilsGuichet.MotifLong;
        Assert.Equal(HttpStatusCode.Created, (await c.OperationAsync(Guid.NewGuid(), "Depot", 300_000m)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.OperationAsync(Guid.NewGuid(), "Retrait", 50_000m, piece: ContexteGuichet.NumeroPiece)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.OperationAsync(Guid.NewGuid(), "Depot", 2_000_000m, motif)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.OperationAsync(Guid.NewGuid(), "Depot", 3_000_000m, motif)).StatusCode);
        var autre = await c.Usine.AjouterCompteAsync("Koffi", "Adjovi", 0m);
        await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Virement, 100_000m, destination: autre);

        var attente = await c.Usine.BaseAsync(db => db.Transactions.Where(t => t.Statut == StatutTransaction.EnAttente).ToListAsync());
        Assert.Equal(3, attente.Count);
        Assert.Equal("0", UsineApi.Valeur(await LireAsync(c.Comptable), "NombreSoldesFaux")); // en attente : aucun mouvement
        foreach (var t in attente)
        {
            var r = t.Montant == 3_000_000m
                ? await c.Comptable.PostAsync($"api/transactions/{t.Id}/rejeter", UsineApi.Xml($"<Rejet><Motif>{Motif}</Motif></Rejet>"))
                : await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        }

        Assert.Equal(2_150_000m, await c.SoldeAsync());
        var xml = await LireAsync(c.Comptable);
        Assert.Equal(("2", "0"), (UsineApi.Valeur(xml, "Comptes"), UsineApi.Valeur(xml, "NombreSoldesFaux")));
    }

    [Fact]
    public async Task Un_solde_modifie_hors_operation_est_signale_avec_le_bon_montant()
    {
        await using var c = await ContexteGuichet.CreerAsync(solde: 0m);
        await c.OuvrirEtVerifierAsync();
        await c.OperationAsync(Guid.NewGuid(), "Depot", 300_000m);
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Comptes.SingleAsync()).Crediter(75_000m); // comme une écriture directe en base
            return await db.SaveChangesAsync();
        });

        var solde = Assert.Single((await LireAsync(c.Comptable)).Descendants("Solde"), e => e.HasElements);
        Assert.Equal((c.Compte.NumeroCompte, "Élodie Dossou", 375_000m, 300_000m),
            (UsineApi.Valeur(solde, "NumeroCompte"), UsineApi.Valeur(solde, "Client"), (decimal)solde.Element("Solde")!, (decimal)solde.Element("SoldeCalcule")!));
    }

    [Fact]
    public async Task Seuls_les_ecarts_et_les_caisses_oubliees_sont_listes()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        var juste = await CaisseAsync(c.Usine, c.Guichetier, 5_000m, 1);
        var ecart = await CaisseAsync(c.Usine, c.Guichetier, 4_000m, 2);
        // Un autre guichetier : une caisse oubliée empêche le sien d'en ouvrir une nouvelle.
        var oubliee = await CaisseAsync(c.Usine, await c.Usine.AjouterEmployeAsync("guichet.02", Role.Guichetier), null, 3);
        await c.OuvrirEtVerifierAsync(); // celle d'aujourd'hui, encore ouverte : normale

        var caisses = (await LireAsync(c.Comptable)).Descendants("Caisse").ToList();
        Assert.Equal([(ecart.ToString(), "AExpliquer"), (oubliee.ToString(), "NonCloturee")],
            caisses.Select(x => (UsineApi.Valeur(x, "Id")!, UsineApi.Valeur(x, "Etat")!)));
        Assert.DoesNotContain(caisses, x => UsineApi.Valeur(x, "Id") == juste.ToString());
        Assert.Equal("2", UsineApi.Valeur(await LireAsync(c.Comptable, "api/controle/nombre"), "Caisses"));
        Assert.Equal("SansEcart", (await OutilsGuichet.RefusAsync(await ExpliquerAsync(c.Comptable, juste))).Code);
        Assert.Equal("SansEcart", (await OutilsGuichet.RefusAsync(await ExpliquerAsync(c.Comptable, oubliee))).Code);
    }

    [Fact]
    public async Task Une_explication_est_donnee_une_fois_et_tracee()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        var caisse = await CaisseAsync(c.Usine, c.Guichetier, 4_000m);

        Assert.Equal(HttpStatusCode.BadRequest, (await ExpliquerAsync(c.Comptable, caisse, "trop court")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ExpliquerAsync(c.Comptable, caisse, $"  {Motif}  ")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ExpliquerAsync(c.Comptable, caisse)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ExpliquerAsync(c.Comptable, Guid.NewGuid())).StatusCode);

        var ligne = Assert.Single((await LireAsync(c.Comptable)).Descendants("Caisse"));
        Assert.Equal(("Expliquee", Motif, "compta.01"), (UsineApi.Valeur(ligne, "Etat"), UsineApi.Valeur(ligne, "Motif"), UsineApi.Valeur(ligne, "ExpliquePar")));
        Assert.Equal("0", UsineApi.Valeur(await LireAsync(c.Comptable, "api/controle/nombre"), "Caisses"));
        Assert.Contains(await c.Usine.BaseAsync(db => db.JournauxAudit.ToListAsync()),
            j => j.Action.Contains("explication") && j.Resultat == "204" && j.Motif == Motif);

        c.Usine.Horloge.Avancer(TimeSpan.FromDays(32));
        await using var portee = c.Usine.Services.CreateAsyncScope();
        Assert.Empty((await portee.ServiceProvider.GetRequiredService<ControleService>().LireAsync(CancellationToken.None)).Caisses);
    }

    [Fact]
    public async Task Personne_n_explique_l_ecart_de_sa_propre_caisse()
    {
        await using var usine = new UsineApi();
        var admin = await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var client = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "admin.01"));

        Assert.Equal(ControleService.CodeQuatreYeux,
            (await OutilsGuichet.RefusAsync(await ExpliquerAsync(client, await CaisseAsync(usine, admin, 4_000m)))).Code);
    }

    /// <summary>Le vrai parcours : le guichetier travaille, ne revient pas, le comptable compte sa caisse, une autre personne explique l'écart.</summary>
    [Fact]
    public async Task Un_comptable_cloture_la_caisse_d_un_absent_mais_n_explique_pas_l_ecart_qu_il_a_compte()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync(100_000m);
        Assert.Equal(HttpStatusCode.Created, (await c.OperationAsync(Guid.NewGuid(), "Depot", 50_000m)).StatusCode);
        var caisse = await c.Usine.BaseAsync(db => db.Caisses.Select(x => x.Id).SingleAsync());
        Assert.Equal(ControleService.CodeCaisseDuJour, (await OutilsGuichet.RefusAsync(await CloturerAsync(c.Comptable, caisse))).Code);

        c.Usine.Horloge.Avancer(TimeSpan.FromDays(1));
        var compta = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "compta.01"));
        Assert.Equal(HttpStatusCode.BadRequest, (await CloturerAsync(compta, caisse, "")).StatusCode); // montant oublié : pas zéro
        Assert.Equal(HttpStatusCode.BadRequest, (await CloturerAsync(compta, caisse, "<EspecesComptees>-1</EspecesComptees>")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await CloturerAsync(compta, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await CloturerAsync(compta, caisse, "<EspecesComptees>140000</EspecesComptees>")).StatusCode);
        Assert.Equal("CaisseCloturee", (await OutilsGuichet.RefusAsync(await CloturerAsync(compta, caisse))).Code);

        var ligne = Assert.Single((await LireAsync(compta)).Descendants("Caisse"));
        Assert.Equal(("AExpliquer", "compta.01", 150_000m, 140_000m), (UsineApi.Valeur(ligne, "Etat"), UsineApi.Valeur(ligne, "ClotureePar"),
            (decimal)ligne.Element("EspecesAttendues")!, (decimal)ligne.Element("EspecesComptees")!));
        Assert.Contains(await c.Usine.BaseAsync(db => db.JournauxAudit.ToListAsync()),
            j => j.Action.EndsWith("/cloture", StringComparison.Ordinal) && j.Resultat == "204" && j.Motif == Motif && j.Sensible);

        Assert.Equal(ControleService.CodeQuatreYeux, (await OutilsGuichet.RefusAsync(await ExpliquerAsync(compta, caisse))).Code);
        await c.Usine.AjouterEmployeAsync("compta.02", Role.Comptable);
        var autre = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "compta.02"));
        Assert.Equal(HttpStatusCode.NoContent, (await ExpliquerAsync(autre, caisse)).StatusCode);

        // De retour, le guichetier peut rouvrir une caisse.
        var guichet = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "guichet.01"));
        Assert.Equal(HttpStatusCode.OK, (await guichet.PostAsync("api/guichet/caisse/ouvrir",
            UsineApi.Xml("<OuvertureCaisse><FondsOuverture>1000</FondsOuverture></OuvertureCaisse>"))).StatusCode);
    }

    [Fact]
    public async Task Personne_ne_cloture_ici_sa_propre_caisse()
    {
        await using var usine = new UsineApi();
        var admin = await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var client = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "admin.01"));
        Assert.Equal(ControleService.CodeQuatreYeux, (await OutilsGuichet.RefusAsync(await CloturerAsync(client, await CaisseAsync(usine, admin, null)))).Code);
    }

    /// <summary>Un guichetier garde son rôle tant que sa caisse est ouverte ; désactiver son compte reste possible.</summary>
    [Fact]
    public async Task Le_role_ne_change_pas_tant_qu_une_caisse_est_ouverte()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.Usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var admin = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "admin.01"));
        var caisse = await CaisseAsync(c.Usine, c.Guichetier, null);
        Task<HttpResponseMessage> Changer(string role) => admin.PutAsync($"api/employes/{c.Guichetier.Id}/role",
            UsineApi.Xml($"<ChangementRole><Role>{role}</Role><Motif>{Motif}</Motif></ChangementRole>"));

        var refus = await OutilsGuichet.RefusAsync(await Changer("Conseiller"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CaisseOuverte"), (refus.Statut, refus.Code));
        Assert.Equal(HttpStatusCode.OK, (await Changer("Guichetier")).StatusCode); // même rôle : rien ne change
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"api/employes/{c.Guichetier.Id}/desactiver",
            UsineApi.Xml($"<ChangementEtat><Motif>{Motif}</Motif></ChangementEtat>"))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await CloturerAsync(c.Comptable, caisse)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Changer("Conseiller")).StatusCode);
    }

    [Theory]
    [InlineData(Role.Guichetier)]
    [InlineData(Role.Conseiller)]
    [InlineData(Role.RH)]
    public async Task Reserve_a_la_comptabilite(Role role)
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("autre.01", role);
        var client = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "autre.01"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/controle")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/controle/nombre")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ExpliquerAsync(client, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CloturerAsync(client, Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task Le_controle_automatique_se_fait_une_fois_par_jour_a_partir_de_six_heures()
    {
        await using var c = await ContexteGuichet.CreerAsync(solde: 1_000m); // solde sans opération : faux
        // Demain à 5 h 59 en heure d'agence (UTC+1).
        var maintenant = c.Usine.Horloge.GetUtcNow();
        c.Usine.Horloge.Avancer(new DateTimeOffset(maintenant.UtcDateTime.Date, TimeSpan.Zero).AddDays(1).AddHours(4).AddMinutes(59) - maintenant);
        Assert.False(await ControlerAsync(c.Usine));

        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(1));
        Assert.True(await ControlerAsync(c.Usine));
        Assert.False(await ControlerAsync(c.Usine));

        var trace = await c.Usine.BaseAsync(db => db.ControlesSoldes.SingleAsync());
        Assert.Equal((1, 1), (trace.Comptes, trace.SoldesFaux));
        c.Usine.Horloge.Avancer(TimeSpan.FromDays(1));
        Assert.True(await ControlerAsync(c.Usine));
    }

    /// <summary>La base en mémoire accepte des requêtes que PostgreSQL refuserait : on vérifie que celle-ci se traduit, sans base.</summary>
    [Fact]
    public void Le_recalcul_des_soldes_est_une_seule_requete_postgresql()
    {
        using var db = new StarBankDbContext(new DbContextOptionsBuilder<StarBankDbContext>().UseNpgsql("Host=inutilise").Options);
        var sql = ControleService.SoldesFaux(db).ToQueryString();
        Assert.Contains("\"Transactions\"", sql);
        Assert.Contains("CASE", sql);
        Assert.DoesNotContain(";\n", sql.TrimEnd());
    }

    [FactPostgres]
    public async Task Le_recalcul_trouve_le_solde_faux_sur_postgresql()
    {
        await using var usine = await UsinePostgres.CreerAsync();
        var compte = await usine.AjouterCompteAsync("Élodie", "Dossou", 1_000m);
        await usine.AjouterCompteAsync("Koffi", "Adjovi", 0m);
        var faux = await usine.BaseAsync(db => ControleService.SoldesFaux(db).SingleAsync());
        Assert.Equal((compte.NumeroCompte, 1_000m, 0m), (faux.NumeroCompte, faux.Solde, faux.SoldeCalcule));
        Assert.Equal(1, await usine.BaseAsync(db => ControleService.SoldesFaux(db).CountAsync()));
    }
}
