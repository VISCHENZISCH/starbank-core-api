extern alias EspaceClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Portail;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using CotePortail = EspaceClient::StarBank.Portail.Donnees;
using Demande = EspaceClient::StarBank.Portail.Demandes.DemandeOuverture;
using Utilisateur = EspaceClient::StarBank.Portail.Identite.Utilisateur;

namespace StarBank.Contrats.Tests;

/// <summary>
/// CoreSync entre deux vraies bases PostgreSQL, avec les migrations des deux programmes et les rôles du serveur
/// (deploy/starlab/db-portail-roles.sql). Un seul test : les rôles sont communs à tout le serveur jetable.
/// </summary>
public class PortailPostgresTests
{
    private const string MotDePasse = "jetable";
    private readonly string _base = "starbank_portail_test_" + Guid.NewGuid().ToString("N");

    private string Connexion(string? role = null)
    {
        var c = new NpgsqlConnectionStringBuilder(UsinePostgres.Serveur) { Database = _base, Pooling = false };
        if (role is not null) (c.Username, c.Password) = (role, MotDePasse);
        return c.ConnectionString;
    }

    private static async Task ExecuterAsync(string connexion, string sql)
    {
        await using var c = new NpgsqlConnection(connexion);
        await c.OpenAsync();
        await using var commande = new NpgsqlCommand(sql, c);
        await commande.ExecuteNonQueryAsync();
    }

    private async Task<T> PortailAsync<T>(string role, Func<CotePortail.PortailDbContext, Task<T>> action)
    {
        await using var db = new CotePortail.PortailDbContext(
            new DbContextOptionsBuilder<CotePortail.PortailDbContext>().UseNpgsql(Connexion(role)).Options);
        return await action(db);
    }

    private async Task RefuseAsync(string role, string sql) =>
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege,
            (await Assert.ThrowsAsync<PostgresException>(() => ExecuterAsync(Connexion(role), sql))).SqlState);

    [FactPostgres]
    public async Task CoreSync_travaille_avec_les_seuls_droits_du_serveur()
    {
        await ExecuterAsync(UsinePostgres.Serveur!, $"CREATE DATABASE {_base}");
        try
        {
            using var lecteur = new StreamReader(typeof(PortailPostgresTests).Assembly.GetManifestResourceStream("db-portail-roles.sql")!);
            await ExecuterAsync(Connexion(), (await lecteur.ReadToEndAsync()).Replace("DATABASE starbank_portail ", $"DATABASE {_base} "));
            foreach (var role in new[] { "portail_proprietaire", "portail_app", "portail_core_sync", "portail_sauvegarde" })
                await ExecuterAsync(Connexion(), $"ALTER ROLE {role} PASSWORD '{MotDePasse}'");
            await PortailAsync("portail_proprietaire", async db => { await db.Database.MigrateAsync(); return 0; });

            await using var api = await UsinePostgres.CreerAsync(portail: Connexion("portail_core_sync"));
            var maintenant = api.Horloge.GetUtcNow().UtcDateTime;
            var client = new Client
            {
                NumeroClient = "C-00000001", Prenom = "Awa", Nom = "Houénou", Telephone = "+229 01 97 11 22 33", Email = "awa@test.bj", Adresse = "Cotonou",
                Civilite = Civilite.Madame
            };
            var compte = new Compte { Client = client, NumeroCompte = "BJ0010000001", Intitule = "Compte courant", Type = TypeCompte.Courant, Devise = "XOF" };
            compte.Crediter(75_000m);
            await api.BaseAsync(async db =>
            {
                db.Comptes.Add(compte);
                db.AccesEnLigne.Add(new AccesEnLigne { Client = client, Etat = EtatAcces.Actif, ActiveLe = maintenant });
                return await db.SaveChangesAsync();
            });

            // Le portail dépose une demande et enregistre un client connecté.
            var utilisateur = new Utilisateur { Id = Guid.NewGuid(), UserName = "C-00000001", ClientId = client.Id, DerniereConnexion = maintenant, TwoFactorEnabled = true };
            await PortailAsync("portail_app", async db =>
            {
                db.Users.Add(utilisateur);
                db.Demandes.Add(new Demande
                {
                    Reference = "DEM-POSTGRES", Cle = Guid.NewGuid(), Pays = "bj", Civilite = CotePortail.Civilite.Monsieur, Prenom = "Koffi", Nom = "Dossou",
                    DateNaissance = new DateOnly(1998, 5, 14), Courriel = "koffi@test.bj", Telephone = "2290197000000", Ville = "Cotonou",
                    VersionAccords = "2026-12", RecueLe = maintenant
                });
                return await db.SaveChangesAsync();
            });

            // Deux passages : le second ne doit rien trouver à refaire.
            for (var i = 0; i < 2; i++)
            {
                await using var portee = api.Services.CreateAsyncScope();
                var sync = portee.ServiceProvider.GetRequiredService<CoreSync>();
                await sync.PousserAsync(default);
                await sync.ReleverConnexionsAsync(default);
                await sync.ReleverDemandesAsync(default);
            }

            Assert.Equal((75_000m, "Houénou"), await PortailAsync("portail_app", async db =>
                ((await db.Comptes.SingleAsync()).Solde, (await db.Clients.SingleAsync()).Nom)));
            Assert.Equal("DEM-POSTGRES", await api.BaseAsync(async db => (await db.DemandesOuverture.SingleAsync()).Reference));
            Assert.True(await api.BaseAsync(async db => (await db.AccesEnLigne.SingleAsync()).DoubleAuthentification));

            // Effacement des demandes relevées depuis une heure.
            api.Horloge.Avancer(TimeSpan.FromHours(2));
            await using (var portee = api.Services.CreateAsyncScope())
                await portee.ServiceProvider.GetRequiredService<CoreSync>().ReleverDemandesAsync(default);
            Assert.False(await PortailAsync("portail_app", db => db.Demandes.AnyAsync()));

            // Ce que chacun ne doit pas pouvoir faire.
            await RefuseAsync("portail_app", """UPDATE projection."Comptes" SET "Solde" = 1""");
            await RefuseAsync("portail_app", """UPDATE projection."Clients" SET "Acces" = 'Actif'""");
            await RefuseAsync("portail_app", """DELETE FROM demandes."Ouvertures" """);
            await RefuseAsync("portail_core_sync", """SELECT "PasswordHash" FROM identite."AspNetUsers" """);
            await RefuseAsync("portail_core_sync", """SELECT * FROM identite."Sessions" """);
            await RefuseAsync("portail_core_sync", """UPDATE identite."AspNetUsers" SET "TwoFactorEnabled" = false""");
            await RefuseAsync("portail_sauvegarde", """DELETE FROM projection."Comptes" """);
            await ExecuterAsync(Connexion("portail_sauvegarde"), """SELECT * FROM identite."AspNetUsers" """);
        }
        finally
        {
            await ExecuterAsync(UsinePostgres.Serveur!, $"DROP DATABASE IF EXISTS {_base} WITH (FORCE)");
        }
    }
}
