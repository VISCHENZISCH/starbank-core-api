using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Portail;
using StarBank.Api.Tests.Conseil;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Portail;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Portail;

namespace StarBank.Api.Tests.Portail;

/// <summary>CoreSync entre deux bases en mémoire : ce qui part au portail, ce qui en revient, et rien d'autre.</summary>
public class CoreSyncTests
{
    private static async Task PasserAsync(ContexteConseil c, Func<CoreSync, Task> etape)
    {
        await using var portee = c.Usine.Services.CreateAsyncScope();
        await etape(portee.ServiceProvider.GetRequiredService<CoreSync>());
    }

    private static Task PousserAsync(ContexteConseil c) => PasserAsync(c, s => s.PousserAsync(default));
    private static Task ReleverAsync(ContexteConseil c) => PasserAsync(c, s => s.ReleverDemandesAsync(default));

    private static async Task<T> PortailAsync<T>(ContexteConseil c, Func<PortailDbContext, Task<T>> action)
    {
        await using var portee = c.Usine.Services.CreateAsyncScope();
        return await action(portee.ServiceProvider.GetRequiredService<PortailDbContext>());
    }

    private static Task<List<OperationProjetee>> OperationsAsync(ContexteConseil c, Guid compte) =>
        PortailAsync(c, p => p.Operations.AsNoTracking().Where(o => o.CompteId == compte).OrderBy(o => o.Date).ToListAsync());

    internal static OuvertureDeposee Deposee(string nom = "Dossou", DateTime? recueLe = null, string telephone = "2290197000000") => new()
    {
        Id = Guid.NewGuid(), Reference = $"DEM-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}", Pays = "bj", Civilite = Civilite.Monsieur,
        Prenom = "Koffi", Nom = nom, DateNaissance = new DateOnly(1998, 5, 14), Courriel = "koffi@test.bj", Telephone = telephone,
        Ville = "Cotonou", VersionAccords = "2026-12", RecueLe = recueLe ?? new DateTime(2026, 12, 26, 9, 0, 0, DateTimeKind.Utc)
    };

    private static Task DeposerAsync(ContexteConseil c, params OuvertureDeposee[] demandes) =>
        PortailAsync(c, async p => { p.Ouvertures.AddRange(demandes); return await p.SaveChangesAsync(); });

    [Fact]
    public async Task Seuls_les_clients_avec_un_acces_partent_au_portail_avec_leurs_operations_executees()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (awa, compte) = await c.AjouterClientAsync(c.A, "Awa", "Houénou", solde: 60_000m);
        var (_, autre) = await c.AjouterClientAsync(c.A, "Serge", "Tossou");
        await c.AjouterAccesAsync(awa);
        var jour = c.Maintenant.AddDays(-3);
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 100_000m, jour);
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 30_000m, jour.AddHours(1));
        await c.AjouterOperationAsync(compte, TypeTransaction.Virement, 20_000m, jour.AddHours(2), autre, StatutTransaction.Validee);
        await c.AjouterOperationAsync(autre, TypeTransaction.Virement, 10_000m, jour.AddHours(3), compte);
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 5_000m, jour.AddHours(4), statut: StatutTransaction.EnAttente);

        await PousserAsync(c);

        var client = await PortailAsync(c, p => p.Clients.AsNoTracking().SingleAsync());
        Assert.Equal((awa.Id, awa.NumeroClient, "Awa", EtatAcces.Actif), (client.Id, client.NumeroClient, client.Prenom, client.Acces));
        var copie = await PortailAsync(c, p => p.Comptes.AsNoTracking().SingleAsync());
        Assert.Equal((compte.NumeroCompte, 60_000m, false), (copie.Numero, copie.Solde, copie.Bloque));
        Assert.Equal([100_000m, -30_000m, -20_000m, 10_000m], (await OperationsAsync(c, compte.Id)).Select(o => o.Montant));
        Assert.Empty(await OperationsAsync(c, autre.Id)); // l'autre titulaire n'a pas d'accès en ligne
        Assert.Equal(c.Maintenant, (await PortailAsync(c, p => p.Releves.AsNoTracking().SingleAsync())).Le);
    }

    [Fact]
    public async Task Un_nouveau_passage_n_ajoute_que_les_differences()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (awa, compte) = await c.AjouterClientAsync(c.A, "Awa", "Houénou", solde: 1_000m);
        await c.AjouterAccesAsync(awa);
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 1_000m, c.Maintenant.AddDays(-1));
        await PousserAsync(c);
        await PousserAsync(c);
        Assert.Single(await OperationsAsync(c, compte.Id));

        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 500m, c.Maintenant);
        await c.Usine.BaseAsync(async db =>
        {
            var x = await db.Comptes.SingleAsync(x => x.Id == compte.Id);
            x.Crediter(500m);
            x.Bloque = true;
            return await db.SaveChangesAsync();
        });
        c.Usine.Horloge.Avancer(TimeSpan.FromSeconds(10));
        await PousserAsync(c);

        Assert.Equal(2, (await OperationsAsync(c, compte.Id)).Count);
        var copie = await PortailAsync(c, p => p.Comptes.AsNoTracking().SingleAsync());
        Assert.Equal((1_500m, true), (copie.Solde, copie.Bloque));
        Assert.Equal(c.Maintenant, (await PortailAsync(c, p => p.Releves.AsNoTracking().SingleAsync())).Le);
    }

    [Fact]
    public async Task Le_gel_et_la_desactivation_du_client_ferment_l_acces_au_portail()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (gele, _) = await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        var (inactif, _) = await c.AjouterClientAsync(c.A, "Serge", "Tossou");
        await c.AjouterAccesAsync(gele);
        await c.AjouterAccesAsync(inactif);
        var disparu = Guid.NewGuid();
        await PortailAsync(c, async p =>
        {
            p.Clients.Add(new ClientProjete { Id = disparu, NumeroClient = "CLI999", CodeEmpreinte = "x", Acces = EtatAcces.Actif });
            return await p.SaveChangesAsync();
        });
        await PousserAsync(c);

        await c.ConseilA.PostAsync($"api/clients/{gele.Id}/acces-en-ligne/gel", ContexteConseil.Decision());
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Clients.SingleAsync(x => x.Id == inactif.Id)).Actif = false;
            return await db.SaveChangesAsync();
        });
        await PousserAsync(c);

        var clients = await PortailAsync(c, p => p.Clients.AsNoTracking().ToListAsync());
        Assert.Equal(3, clients.Count);
        Assert.All(clients, x => Assert.Equal(EtatAcces.Gele, x.Acces));
        Assert.Null(clients.Single(x => x.Id == disparu).CodeEmpreinte);
    }

    [Fact]
    public async Task Le_code_envoye_par_e_mail_est_verifiable_au_portail_et_expire()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (awa, _) = await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        await c.AjouterAccesAsync(awa);
        await c.ConseilA.PostAsync($"api/clients/{awa.Id}/acces-en-ligne/nouveau-code", null);
        await PousserAsync(c);
        Assert.Null((await PortailAsync(c, p => p.Clients.AsNoTracking().SingleAsync())).CodeEmpreinte); // l'ancien ne vaut déjà plus rien

        var (_, _, message) = Assert.Single(await c.CourrielsPartisAsync());
        await PousserAsync(c);

        Assert.Contains(awa.NumeroClient, message);
        Assert.Contains("48 heures", message);
        Assert.DoesNotContain("http", message);
        var client = await PortailAsync(c, p => p.Clients.AsNoTracking().SingleAsync());
        var attendue = Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(UsineApi.CleCodesPortail,
            System.Text.Encoding.UTF8.GetBytes($"PORTAIL:{awa.Id:N}:{c.Courriels.DernierCode()}")));
        Assert.Equal((attendue, c.Maintenant.AddHours(48)), (client.CodeEmpreinte, client.CodeExpireLe));
    }

    [Fact]
    public async Task Les_connexions_des_clients_reviennent_dans_le_back_office()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (awa, _) = await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        var (serge, _) = await c.AjouterClientAsync(c.A, "Serge", "Tossou");
        await c.AjouterAccesAsync(awa);
        var ancienne = c.Maintenant.AddDays(-2);
        await c.AjouterAccesAsync(serge, derniereConnexion: ancienne);
        var quand = c.Maintenant.AddMinutes(-5);
        await PortailAsync(c, async p =>
        {
            p.Connexions.AddRange(new ConnexionClient { ClientId = awa.Id, DerniereConnexion = quand, TwoFactorEnabled = true },
                new ConnexionClient { ClientId = serge.Id });
            return await p.SaveChangesAsync();
        });

        await PasserAsync(c, s => s.ReleverConnexionsAsync(default));

        var acces = await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().ToDictionaryAsync(a => a.ClientId));
        Assert.Equal((quand, true), (acces[awa.Id].DerniereConnexion, acces[awa.Id].DoubleAuthentification));
        Assert.Equal(ancienne, acces[serge.Id].DerniereConnexion); // réactivé sans s'être reconnecté : la date connue reste
    }

    [Fact]
    public async Task Une_demande_est_relevee_une_seule_fois_puis_effacee_du_portail()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var demande = Deposee();
        await DeposerAsync(c, demande);

        await ReleverAsync(c);
        // Comme si l'API s'était arrêtée avant de marquer la ligne au portail.
        await PortailAsync(c, async p => { (await p.Ouvertures.SingleAsync()).ReleveeLe = null; return await p.SaveChangesAsync(); });
        await ReleverAsync(c);

        var enBase = await c.Usine.BaseAsync(db => db.DemandesOuverture.AsNoTracking().SingleAsync());
        Assert.Equal((demande.Id, demande.Reference, "Koffi", "koffi@test.bj", Civilite.Monsieur), (enBase.Id, enBase.Reference, enBase.Prenom, enBase.Email, enBase.Civilite));
        Assert.Equal(1, await PortailAsync(c, p => p.Ouvertures.CountAsync())); // gardée une heure pour un second envoi du formulaire

        c.Usine.Horloge.Avancer(CoreSync.GardeDemande);
        await ReleverAsync(c);
        Assert.Equal(0, await PortailAsync(c, p => p.Ouvertures.CountAsync()));
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.DemandesOuverture.CountAsync()));
    }

    [Fact]
    public async Task Une_demande_que_le_portail_n_aurait_pas_du_accepter_est_ecartee_sans_bloquer_les_autres()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await DeposerAsync(c, Deposee("Ligne\nmasquée"), Deposee(telephone: "<script>"), Deposee("Bonne"));

        await ReleverAsync(c);

        Assert.Equal("Bonne", (await c.Usine.BaseAsync(db => db.DemandesOuverture.AsNoTracking().SingleAsync())).Nom);
        Assert.Equal(0, await PortailAsync(c, p => p.Ouvertures.CountAsync(o => o.ReleveeLe == null)));
    }

    [Theory]
    [InlineData("ConnectionStrings:Portail")]
    [InlineData("Portail:CleCodes")]
    public void Un_seul_des_deux_reglages_empeche_le_demarrage(string manquant)
    {
        using var usine = new UsineApi { Configuration = { [manquant] = "" } };
        Assert.Contains("vont ensemble", Assert.Throws<InvalidOperationException>(() => usine.CreateClient()).Message);
    }

    [Fact]
    public async Task Sans_espace_client_l_API_demarre_et_les_codes_partent_quand_meme()
    {
        await using var c = await ContexteConseil.CreerAsync(u =>
        {
            u.Configuration["ConnectionStrings:Portail"] = "";
            u.Configuration["Portail:CleCodes"] = "";
        });
        Assert.Null(c.Usine.Services.CreateScope().ServiceProvider.GetService<CoreSync>());
        var (awa, _) = await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        await c.AjouterAccesAsync(awa);
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PostAsync($"api/clients/{awa.Id}/acces-en-ligne/nouveau-code", null)).StatusCode);
        Assert.Single(await c.CourrielsPartisAsync());
    }

    [Fact]
    public async Task La_tache_de_fond_fait_les_trois_etapes()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (awa, _) = await c.AjouterClientAsync(c.A, "Awa", "Houénou");
        await c.AjouterAccesAsync(awa);
        await DeposerAsync(c, Deposee());
        using var tache = ActivatorUtilities.CreateInstance<CoreSyncEnFond>(c.Usine.Services);

        await tache.StartAsync(default);
        for (var i = 0; i < 100 && await c.Usine.BaseAsync(db => db.DemandesOuverture.CountAsync()) == 0; i++) await Task.Delay(50);
        await tache.StopAsync(default);

        Assert.Equal(1, await c.Usine.BaseAsync(db => db.DemandesOuverture.CountAsync()));
        Assert.Equal(1, await PortailAsync(c, p => p.Clients.CountAsync()));
    }
}
