using System.Collections.Concurrent;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using StarBank.Api.Courriels;
using StarBank.Api.Tests.Conseil;
using StarBank.Application.Courriels;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Courriels;

/// <summary>File d'attente des e-mails : rien de secret en base, essais répétés, et jamais d'effet sur l'opération.</summary>
public class FileCourrielsTests
{
    private static Task<List<CourrielAEnvoyer>> FileAsync(ContexteConseil c) =>
        c.Usine.BaseAsync(db => db.Courriels.AsNoTracking().OrderBy(x => x.CreeLe).ToListAsync());

    private static async Task DemanderCodeAsync(ContexteConseil c, Client client) =>
        Assert.Equal(HttpStatusCode.OK, (await c.ConseilA.PostAsync($"api/clients/{client.Id}/acces-en-ligne/nouveau-code", null)).StatusCode);

    private static async Task<(ContexteConseil, Client)> AvecAccesAsync()
    {
        var c = await ContexteConseil.CreerAsync();
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: "elodie@test.bj");
        await c.AjouterAccesAsync(client);
        return (c, client);
    }

    [Fact]
    public async Task L_e_mail_est_en_file_avec_l_operation_puis_l_adresse_est_effacee_apres_l_envoi()
    {
        var (c, client) = await AvecAccesAsync();
        await using var _ = c;

        await DemanderCodeAsync(c, client);

        var attente = Assert.Single(await FileAsync(c));
        Assert.Equal((StatutCourriel.EnAttente, "elodie@test.bj", 0), (attente.Statut, attente.Adresse, attente.Essais));
        Assert.Empty(c.Courriels.Envoyes);

        Assert.Single(await c.CourrielsPartisAsync());
        var envoye = Assert.Single(await FileAsync(c));
        Assert.Equal((StatutCourriel.Envoye, (string?)null, 1), (envoye.Statut, envoye.Adresse, envoye.Essais));
        Assert.Equal(c.Maintenant, envoye.TermineLe);

        Assert.Single(await c.CourrielsPartisAsync()); // un passage de plus n'envoie rien de plus
    }

    [Fact]
    public async Task Une_panne_n_empeche_pas_l_operation_et_l_envoi_reprend_a_l_heure_prevue()
    {
        var (c, client) = await AvecAccesAsync();
        await using var _ = c;
        c.Courriels.EchouerAuProchainEnvoi = true;

        await DemanderCodeAsync(c, client);
        Assert.Empty(await c.CourrielsPartisAsync());

        var manque = Assert.Single(await FileAsync(c));
        Assert.Equal((StatutCourriel.EnAttente, 1, nameof(InvalidOperationException)), (manque.Statut, manque.Essais, manque.Cause));
        Assert.Equal(c.Maintenant.AddMinutes(1), manque.ProchainEssaiLe);
        Assert.Empty(await c.CourrielsPartisAsync()); // trop tôt

        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(1));
        Assert.Single(await c.CourrielsPartisAsync());
        Assert.Null(Assert.Single(await FileAsync(c)).Cause);
    }

    [Fact]
    public async Task Ni_le_code_ni_l_adresse_n_apparaissent_dans_les_journaux()
    {
        var journaux = new JournalCapture();
        await using var c = await ContexteConseil.CreerAsync(u =>
        {
            u.Configuration["Logging:LogLevel:Default"] = "Trace";
            u.Configuration["Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command"] = "Trace";
            u.ServicesSupplementaires += s => s.AddSingleton<ILoggerProvider>(journaux);
        });
        var (client, _) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", email: "elodie.secret@test.bj");
        await c.AjouterAccesAsync(client);
        c.Courriels.EchouerAuProchainEnvoi = true;

        await DemanderCodeAsync(c, client);
        await c.CourrielsPartisAsync();
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(1));
        await c.CourrielsPartisAsync();

        Assert.Contains(journaux.Lignes, l => l.Contains("essai 1 sur 8"));
        // Le code entier, pas une suite de chiffres noyée dans un identifiant ou une durée.
        var code = new System.Text.RegularExpressions.Regex($@"(?<![0-9a-zA-Z.,]){c.Courriels.DernierCode()}(?![0-9a-zA-Z])");
        Assert.DoesNotContain(journaux.Lignes, l => code.IsMatch(l) || l.Contains("elodie.secret"));
    }

    [Fact]
    public async Task Apres_le_dernier_essai_l_e_mail_est_abandonne()
    {
        var (c, client) = await AvecAccesAsync();
        await using var _ = c;
        await DemanderCodeAsync(c, client);

        for (var essai = 1; essai <= CourrielAEnvoyer.EssaisMax; essai++)
        {
            Assert.Equal(StatutCourriel.EnAttente, Assert.Single(await FileAsync(c)).Statut);
            c.Courriels.EchouerAuProchainEnvoi = true;
            await c.CourrielsPartisAsync();
            c.Usine.Horloge.Avancer(TimeSpan.FromHours(12));
        }

        var abandonne = Assert.Single(await FileAsync(c));
        Assert.Equal((StatutCourriel.Abandonne, (string?)null, CourrielAEnvoyer.EssaisMax), (abandonne.Statut, abandonne.Adresse, abandonne.Essais));
        c.Courriels.EchouerAuProchainEnvoi = false;
        Assert.Empty(await c.CourrielsPartisAsync());
    }

    [Fact]
    public async Task Deux_demandes_de_code_n_envoient_que_la_plus_recente()
    {
        var (c, client) = await AvecAccesAsync();
        await using var _ = c;

        await DemanderCodeAsync(c, client);
        c.Usine.Horloge.Avancer(TimeSpan.FromSeconds(1));
        await DemanderCodeAsync(c, client);

        Assert.Single(await c.CourrielsPartisAsync());
        var file = await FileAsync(c);
        Assert.Equal([StatutCourriel.Abandonne, StatutCourriel.Envoye], file.Select(x => x.Statut));
        Assert.Equal(FileCourriels.CauseRemplace, file[0].Cause);
    }

    [Theory]
    [InlineData("gel")]
    [InlineData("client inactif")]
    [InlineData("adresse")]
    public async Task Aucun_code_ne_part_si_la_situation_a_change_depuis_la_demande(string changement)
    {
        var (c, client) = await AvecAccesAsync();
        await using var _ = c;
        await DemanderCodeAsync(c, client);
        await c.Usine.BaseAsync(async db =>
        {
            var acces = await db.AccesEnLigne.Include(a => a.Client).SingleAsync();
            if (changement == "gel") acces.Etat = EtatAcces.Gele;
            else if (changement == "adresse") acces.Client!.Email = "autre@test.bj";
            else acces.Client!.Actif = false;
            return await db.SaveChangesAsync();
        });

        Assert.Empty(await c.CourrielsPartisAsync());

        var courriel = Assert.Single(await FileAsync(c));
        Assert.Equal((StatutCourriel.Abandonne, FileCourriels.CauseSansObjet), (courriel.Statut, courriel.Cause));
        Assert.Null((await c.Usine.BaseAsync(db => db.AccesEnLigne.AsNoTracking().SingleAsync())).CodeEmpreinte);
    }

    [Fact]
    public async Task La_tache_de_fond_envoie_sans_qu_on_le_lui_demande_et_s_arrete_proprement()
    {
        var (c, client) = await AvecAccesAsync();
        await using var _ = c;
        await DemanderCodeAsync(c, client);
        using var tache = new EnvoiCourrielsEnFond(
            c.Usine.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<EnvoiCourrielsEnFond>.Instance);

        await tache.StartAsync(CancellationToken.None);
        for (var i = 0; i < 100 && (await FileAsync(c))[0].Statut == StatutCourriel.EnAttente; i++) await Task.Delay(50);
        await tache.StopAsync(CancellationToken.None);

        Assert.Equal(StatutCourriel.Envoye, Assert.Single(await FileAsync(c)).Statut);
        Assert.Single(c.Courriels.Envoyes);
        Assert.True(tache.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public void Un_essai_en_cours_n_est_jamais_repris_avant_la_fin_du_delai_d_envoi()
    {
        var debut = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var courriel = new CourrielAEnvoyer { ProchainEssaiLe = debut };

        for (var i = 0; i < CourrielAEnvoyer.EssaisMax; i++)
        {
            courriel.CommencerEssai(debut);
            Assert.True(courriel.ProchainEssaiLe - debut > StarBank.Infrastructure.Courriels.EnvoiCourrielSmtp.DelaiMax);
        }
    }
}

/// <summary>Garde toutes les lignes de journal, tous niveaux compris.</summary>
internal sealed class JournalCapture : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Lignes { get; } = new();

    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Lignes.Enqueue(formatter(state, exception) + exception);
    public void Dispose() { }
}
