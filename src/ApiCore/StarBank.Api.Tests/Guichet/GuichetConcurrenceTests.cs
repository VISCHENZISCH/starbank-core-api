using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Tests.Guichet;

/// <summary>
/// Course entre deux envois de la même clé, et effets du statut Executee sur les statistiques d'administration.
/// </summary>
public class GuichetConcurrenceTests
{
    /// <summary>
    /// Simule PostgreSQL : le premier envoi est enregistré juste avant le second, dont l'UPDATE du compte (jeton xmin)
    /// échoue alors en DbUpdateConcurrencyException, avant même l'index unique de la clé.
    /// </summary>
    private sealed class CourseSimulee(Func<Guid, Task> premierEnvoi) : SaveChangesInterceptor
    {
        private int _declenche;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var cle = eventData.Context!.ChangeTracker.Entries<Transaction>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity.CleIdempotence)
                .FirstOrDefault(c => c is not null);
            if (cle is { } k && Interlocked.Exchange(ref _declenche, 1) == 0)
            {
                await premierEnvoi(k);
                throw new DbUpdateConcurrencyException("Course simulée : le compte a été modifié par le premier envoi.");
            }
            return result;
        }
    }

    [Fact]
    public async Task Deux_envois_simultanes_de_la_meme_cle_sous_le_seuil_donnent_le_rejeu_et_non_un_409()
    {
        ContexteGuichet? ctx = null;
        var course = new CourseSimulee(cle => ctx!.Usine.BaseAsync(async db =>
        {
            var le = ctx.Usine.Horloge.GetUtcNow().UtcDateTime;
            var premiere = new Transaction
            {
                Reference = "TRX-PREMIER-ENVOI", Type = TypeTransaction.Depot, Montant = 100_000m, Libelle = "Dépôt d'espèces",
                DateOperation = le, CompteSourceId = ctx.Compte.Id, EmployeId = ctx.Guichetier.Id, CleIdempotence = cle
            };
            premiere.Executer(le);
            db.Transactions.Add(premiere);
            await db.SaveChangesAsync();
            return 0;
        }));
        await using var c = await ContexteGuichet.CreerAsync(1_000_000m, u =>
            u.ServicesSupplementaires = s => s.ConfigureDbContext<StarBankDbContext>(o => o.AddInterceptors(course)));
        ctx = c;
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 100_000m);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("TRX-PREMIER-ENVOI", UsineApi.Valeur(xml, "Reference"));
        Assert.Equal("Executee", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    [Fact]
    public async Task Un_vrai_conflit_sur_le_compte_sans_cle_deja_vue_reste_un_409()
    {
        await using var c = await ContexteGuichet.CreerAsync(1_000_000m, u =>
            u.ServicesSupplementaires = s => s.ConfigureDbContext<StarBankDbContext>(o =>
                o.AddInterceptors(new CourseSimulee(_ => Task.CompletedTask))));
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 100_000m);

        Assert.Equal(HttpStatusCode.Conflict, reponse.StatusCode);
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
        Assert.Equal(1_000_000m, await c.SoldeAsync());
    }

    [Fact]
    public async Task Les_statistiques_d_administration_comptent_les_operations_executees()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.Usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var admin = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "admin.01"));
        await c.OuvrirEtVerifierAsync();
        await c.OperationAsync(Guid.NewGuid(), "Depot", 50_000m);
        await c.OperationAsync(Guid.NewGuid(), "Depot", 2_000_000m, OutilsGuichet.MotifLong);

        var stats = await UsineApi.LireXmlAsync(await admin.GetAsync("api/admin/statistiques"));

        var transactions = stats.Element("Transactions")!;
        Assert.Equal("1", UsineApi.Valeur(transactions, "Executees"));
        Assert.Equal("1", UsineApi.Valeur(transactions, "EnAttente"));
        Assert.Equal("0", UsineApi.Valeur(transactions, "Validees"));
    }
}
