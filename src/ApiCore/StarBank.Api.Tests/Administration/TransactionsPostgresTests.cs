using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Persistence;

namespace StarBank.Api.Tests.Administration;

/// <summary>
/// Ce que la base en mémoire ne sait pas prouver : l'annulation réelle d'une action sans trace (C5) et deux demandes
/// réellement simultanées (C6). Voir <see cref="AuditTransactionnelTests"/> pour le reste.
/// </summary>
public class TransactionsPostgresTests
{
    private const string Motif = "<Motif>Motif de test suffisamment long pour l'audit</Motif>";

    /// <summary>
    /// Retient chaque demande juste avant l'enregistrement d'un employé, jusqu'à l'arrivée de la seconde : les deux ont
    /// alors lu la base avant que l'une ou l'autre n'écrive.
    /// </summary>
    private sealed class RendezVous : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _deuxArrivees = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivees;

        /// <summary>À activer après la préparation : les connexions enregistrent elles aussi l'employé.</summary>
        public volatile bool Actif;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData donnees, InterceptionResult<int> resultat, CancellationToken ct = default)
        {
            if (Actif && donnees.Context!.ChangeTracker.Entries<Employe>().Any(e => e.State is EntityState.Added or EntityState.Modified))
            {
                if (Interlocked.Increment(ref _arrivees) == 2) _deuxArrivees.SetResult();
                await _deuxArrivees.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            }
            return resultat;
        }
    }

    private static Task<HttpResponseMessage> EnvoyerAsync(HttpClient client, Guid cible, string action) => action == "role"
        ? client.PutAsync($"api/employes/{cible}/role", UsineApi.Xml("<ChangementRole><Role>Guichetier</Role><Motif>Motif de test suffisamment long pour l'audit</Motif></ChangementRole>"))
        : client.PostAsync($"api/employes/{cible}/{action}", UsineApi.Xml($"<ChangementEtat>{Motif}</ChangementEtat>"));

    private static Task<List<string>> ResultatsAsync(UsineApi usine) => usine.BaseAsync(db => db.JournauxAudit
        .Where(j => j.Action.Contains("api/employes")).Select(j => j.Resultat).OrderBy(r => r).ToListAsync());

    [TheoryPostgres]
    [InlineData("desactiver", "desactiver")]
    [InlineData("role", "role")]
    [InlineData("desactiver", "role")]
    public async Task Deux_administrateurs_qui_s_ecartent_en_meme_temps_un_seul_y_parvient(string actionA, string actionB)
    {
        var rendezVous = new RendezVous();
        await using var usine = await UsinePostgres.CreerAsync(s =>
            s.ConfigureDbContext<StarBankDbContext>(o => o.AddInterceptors(rendezVous)));
        var a = await usine.AjouterEmployeAsync("admin.a", Role.Administrateur);
        var b = await usine.AjouterEmployeAsync("admin.b", Role.Administrateur);
        var clientA = usine.ClientXml(await usine.ConnexionCompleteAsync("admin.a"));
        var clientB = usine.ClientXml(await usine.ConnexionCompleteAsync("admin.b"));
        rendezVous.Actif = true;

        var reponses = await Task.WhenAll(EnvoyerAsync(clientA, b.Id, actionA), EnvoyerAsync(clientB, a.Id, actionB));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], reponses.Select(r => r.StatusCode).Order());
        Assert.Equal(1, await usine.BaseAsync(db => db.Employes.CountAsync(e => e.Role == Role.Administrateur && e.Actif)));
        Assert.Equal(["200", "409"], await ResultatsAsync(usine));
    }

    [FactPostgres]
    public async Task Une_trace_refusee_par_la_base_annule_vraiment_l_action()
    {
        await using var usine = await UsinePostgres.CreerAsync();
        await usine.AjouterEmployeAsync("admin.a", Role.Administrateur);
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var admin = usine.ClientXml(await usine.ConnexionCompleteAsync("admin.a"));
        await usine.BaseAsync(db => db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION refuser_trace() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'trace refusée (test)'; END $$;
            CREATE TRIGGER refuser_trace BEFORE INSERT ON "JournauxAudit"
                FOR EACH ROW WHEN (NEW."Action" LIKE '%desactiver' AND NEW."Resultat" LIKE '2%') EXECUTE FUNCTION refuser_trace();
            """));

        var r = await EnvoyerAsync(admin, cible.Id, "desactiver");

        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.True(await usine.BaseAsync(db => db.Employes.Where(e => e.Id == cible.Id).Select(e => e.Actif).SingleAsync()));
        Assert.Equal(["500"], await ResultatsAsync(usine));
    }

    /// <summary>L'index unique refuse la seconde création ; la transaction doit rester utilisable pour relire la première.</summary>
    [FactPostgres]
    public async Task Deux_envois_simultanes_de_la_meme_cle_creent_un_seul_employe()
    {
        var rendezVous = new RendezVous();
        await using var usine = await UsinePostgres.CreerAsync(s =>
            s.ConfigureDbContext<StarBankDbContext>(o => o.AddInterceptors(rendezVous)));
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var rh = usine.ClientXml(await usine.ConnexionCompleteAsync("rh.01"));
        rendezVous.Actif = true;
        var cle = Guid.NewGuid().ToString();
        HttpRequestMessage Requete() => new(HttpMethod.Post, "api/employes")
        {
            Content = UsineApi.Xml("<NouvelEmploye><Matricule>GCH-010</Matricule><Nom>Nouvel employé</Nom><Login>guichet.10</Login>" +
                "<MotDePasse>Provisoire-2026-xyz</MotDePasse><Role>Guichetier</Role></NouvelEmploye>"),
            Headers = { { "Idempotency-Key", cle } }
        };

        var reponses = await Task.WhenAll(rh.SendAsync(Requete()), rh.SendAsync(Requete()));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Created], reponses.Select(r => r.StatusCode).Order());
        Assert.Equal(1, await usine.BaseAsync(db => db.Employes.CountAsync(e => e.Login == "guichet.10")));
        Assert.Equal(["200", "201"], await ResultatsAsync(usine));
    }
}
