using System.Data;
using System.Data.Common;
using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.Api.Audit;
using StarBank.Api.Controllers;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Abstractions;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Tests.Administration;

/// <summary>
/// L'action et sa ligne d'audit dans la même transaction (C5), et transaction sérialisable pour le dernier administrateur (C6).
/// La base en mémoire n'annule rien : ces tests vérifient l'ordre ouverture, audit, validation, et l'absence de validation
/// en cas d'échec. L'annulation elle-même et le conflit entre deux demandes réelles relèvent de PostgreSQL.
/// </summary>
public class AuditTransactionnelTests
{
    private const string Corps = "<ChangementEtat><Motif>Motif de test suffisamment long pour l'audit</Motif></ChangementEtat>";

    /// <summary>Note ce que l'API fait de la transaction ; <see cref="EchecValidation"/> simule un refus de PostgreSQL au COMMIT.</summary>
    private sealed class TemoinTransaction : IOuvreurTransaction
    {
        public List<string> Etapes { get; } = [];
        public Exception? EchecValidation { get; set; }

        public Task<IDbContextTransaction?> OuvrirAsync(IsolationLevel isolation, CancellationToken ct)
        {
            Etapes.Add("ouverte:" + isolation);
            return Task.FromResult<IDbContextTransaction?>(new Fausse(this));
        }

        private sealed class Fausse(TemoinTransaction temoin) : IDbContextTransaction
        {
            private bool _validee;
            public Guid TransactionId { get; } = Guid.NewGuid();

            public void Commit()
            {
                if (temoin.EchecValidation is { } e) throw e;
                _validee = true;
                temoin.Etapes.Add("validée");
            }

            public Task CommitAsync(CancellationToken ct = default) { Commit(); return Task.CompletedTask; }
            public void Rollback() => throw new NotSupportedException();
            public Task RollbackAsync(CancellationToken ct = default) => throw new NotSupportedException();
            public void Dispose() { if (!_validee) temoin.Etapes.Add("annulée"); }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    /// <summary>Note l'écriture de la ligne d'audit d'une action réussie, ou la fait échouer.</summary>
    private sealed class EcritureAudit(TemoinTransaction temoin, bool echoue) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData donnees, InterceptionResult<int> resultat, CancellationToken ct = default)
        {
            var action = donnees.Context!.ChangeTracker.Entries<JournalAudit>().Any(e =>
                e.State == EntityState.Added && e.Entity.Action.Contains("api/employes") && e.Entity.Resultat.StartsWith('2'));
            if (action && echoue) throw new DbUpdateException("Écriture d'audit impossible (simulation).");
            if (action) temoin.Etapes.Add("audit");
            return ValueTask.FromResult(resultat);
        }
    }

    private sealed class ErreurPostgres(string code) : DbException("détail interne de la base")
    {
        public override string SqlState => code;
    }

    private static async Task<(UsineApi Usine, HttpClient Admin, Employe Cible)> PreparerAsync(TemoinTransaction temoin, bool auditEchoue = false)
    {
        var usine = new UsineApi
        {
            ServicesSupplementaires = s =>
            {
                s.RemoveAll<IOuvreurTransaction>();
                s.AddSingleton<IOuvreurTransaction>(temoin);
                s.ConfigureDbContext<StarBankDbContext>(o => o.AddInterceptors(new EcritureAudit(temoin, auditEchoue)));
            }
        };
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var cible = await usine.AjouterEmployeAsync("admin.02", Role.Administrateur);
        return (usine, usine.ClientXml(await usine.ConnexionCompleteAsync("admin.01")), cible);
    }

    private static Task<List<string>> ResultatsAsync(UsineApi usine) => usine.BaseAsync(db =>
        db.JournauxAudit.Where(j => j.Action.Contains("api/employes")).Select(j => j.Resultat).ToListAsync());

    private static Task<HttpResponseMessage> EnvoyerAsync(HttpClient client, Guid cible, string action) => action == "role"
        ? client.PutAsync($"api/employes/{cible}/role", UsineApi.Xml("<ChangementRole><Role>Guichetier</Role><Motif>Motif de test suffisamment long pour l'audit</Motif></ChangementRole>"))
        : client.PostAsync($"api/employes/{cible}/{action}", UsineApi.Xml(Corps));

    [Theory]
    [InlineData("desactiver", IsolationLevel.Serializable)]
    [InlineData("role", IsolationLevel.Serializable)]
    [InlineData("reinitialiser-second-facteur", IsolationLevel.ReadCommitted)]
    public async Task Une_action_reussie_est_notee_une_seule_fois_avant_la_validation(string action, IsolationLevel isolation)
    {
        var temoin = new TemoinTransaction();
        var (usine, admin, cible) = await PreparerAsync(temoin);
        await using var _ = usine;

        var r = await EnvoyerAsync(admin, cible.Id, action);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(["ouverte:" + isolation, "audit", "validée"], temoin.Etapes);
        Assert.Equal(["200"], await ResultatsAsync(usine));
    }

    [Fact]
    public async Task Un_echec_d_audit_annule_l_action_et_ne_repond_pas_un_succes()
    {
        var temoin = new TemoinTransaction();
        var (usine, admin, cible) = await PreparerAsync(temoin, auditEchoue: true);
        await using var _ = usine;

        var r = await EnvoyerAsync(admin, cible.Id, "desactiver");

        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.Equal(["ouverte:Serializable", "annulée"], temoin.Etapes);
        Assert.Equal(["500"], await ResultatsAsync(usine)); // l'échec lui-même est noté, une fois
    }

    [Fact]
    public async Task Un_refus_annule_la_transaction_et_reste_note()
    {
        var temoin = new TemoinTransaction();
        var (usine, admin, _) = await PreparerAsync(temoin);
        await using var __ = usine;
        var soi = await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Login == "admin.01"));

        var r = await EnvoyerAsync(admin, soi.Id, "desactiver");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal(["ouverte:Serializable", "annulée"], temoin.Etapes);
        Assert.Equal(["422"], await ResultatsAsync(usine));
    }

    [Theory]
    [InlineData("desactiver", "40001", false)]
    [InlineData("role", "40001", false)]
    [InlineData("desactiver", "40001", true)] // forme prise à l'enregistrement : EF Core et Npgsql enveloppent l'erreur
    [InlineData("desactiver", "40P01", true)]
    public async Task La_demande_devancee_recoit_un_409_et_rien_n_est_valide(string action, string code, bool enveloppee)
    {
        Exception erreur = new ErreurPostgres(code);
        if (enveloppee) erreur = new InvalidOperationException("transitoire", new DbUpdateException("enregistrement", erreur));
        var temoin = new TemoinTransaction { EchecValidation = erreur };
        var (usine, admin, cible) = await PreparerAsync(temoin);
        await using var _ = usine;

        var r = await EnvoyerAsync(admin, cible.Id, action);

        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var texte = await r.Content.ReadAsStringAsync();
        Assert.Contains("Réessayez", texte);
        Assert.DoesNotContain("détail interne", texte);
        Assert.DoesNotContain("validée", temoin.Etapes);
        Assert.Contains("annulée", temoin.Etapes);
    }

    /// <summary>
    /// Une nouvelle route d'écriture doit porter l'attribut. Exceptions : l'authentification (le compteur d'échecs doit
    /// survivre au refus) et la vérification d'un export, qui ne modifie rien.
    /// </summary>
    [Fact]
    public void Toutes_les_routes_d_ecriture_sont_notees_avec_leur_action()
    {
        var ecritures = typeof(EmployesController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any(a => a.HttpMethods.Any(v => v != "GET")))
            .ToList();
        Assert.NotEmpty(ecritures);

        var sans = ecritures.Where(m => m.GetCustomAttribute<AuditTransactionnelAttribute>() is null)
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}").Order(StringComparer.Ordinal);
        Assert.Equal(
        [
            "AdministrationController.VerifierExport", "AuthController.ChangerMotDePasse", "AuthController.Connexion",
            "AuthController.Deconnexion", "AuthController.SecondFacteur", "AuthController.Verification"
        ], sans);

        var serialisables = ecritures
            .Where(m => m.GetCustomAttribute<AuditTransactionnelAttribute>()?.Isolation == IsolationLevel.Serializable)
            .Select(m => m.Name).Order(StringComparer.Ordinal);
        Assert.Equal(["ChangerRole", "Desactiver", "Transferer"], serialisables);
    }
}
