using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Transactions;

public class TransactionsTests
{
    private const string MotifRejet = "Signature différente du spécimen enregistré.";
    private static readonly DateTime Midi = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    private sealed record Contexte(UsineApi Usine, HttpClient Comptable, Employe EmployeComptable, Employe Guichetier, Compte Compte);

    private static async Task<Contexte> PreparerAsync()
    {
        var usine = new UsineApi();
        var comptable = await usine.AjouterEmployeAsync("compta.01", Role.Comptable);
        var guichetier = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var compte = await usine.AjouterCompteAsync("Élodie", "Dossou");
        var client = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "compta.01"));
        return new Contexte(usine, client, comptable, guichetier, compte);
    }

    private static string Corps(string action) =>
        action == "valider" ? $"<Decision><Motif>{MotifRejet}</Motif></Decision>" : $"<Rejet><Motif>{MotifRejet}</Motif></Rejet>";

    private static string Iso(DateTime d) => Uri.EscapeDataString(new DateTimeOffset(d, TimeSpan.Zero).ToString("o"));

    private static string Decisions(DateTime depuis, DateTime jusqua, string extra = "") =>
        $"api/transactions/decisions?depuis={Iso(depuis)}&jusqua={Iso(jusqua)}{extra}";

    // ---------- En attente ----------

    [Fact]
    public async Task En_attente_liste_les_plus_anciennes_d_abord_avec_leurs_champs()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var recente = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Depot, 5_000m, Midi.AddHours(2));
        var ancienne = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Retrait, 90_000m, Midi);
        await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi);

        var reponse = await c.Comptable.GetAsync("api/transactions/en-attente");

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var liste = (await UsineApi.LireXmlAsync(reponse)).Elements().ToList();
        Assert.Equal([ancienne.Id.ToString(), recente.Id.ToString()], liste.Select(e => UsineApi.Valeur(e, "Id")));
        var premiere = liste[0];
        Assert.Equal(ancienne.Reference, UsineApi.Valeur(premiere, "Reference"));
        Assert.Equal(c.Compte.NumeroCompte, UsineApi.Valeur(premiere, "NumeroCompte"));
        Assert.Equal("Élodie Dossou", UsineApi.Valeur(premiere, "Client"));
        Assert.Equal("Retrait", UsineApi.Valeur(premiere, "Type"));
        Assert.Equal("90000", UsineApi.Valeur(premiere, "Montant"));
        Assert.Equal("guichet.01", UsineApi.Valeur(premiere, "SaisiePar"));
        Assert.Equal(Midi, DateTime.Parse(UsineApi.Valeur(premiere, "SaisieLe")!).ToUniversalTime());
        Assert.Null(UsineApi.Valeur(premiere, "NumeroCompteDestination")); // pas de bénéficiaire hors virement
        Assert.Null(UsineApi.Valeur(premiere, "ClientDestination"));
    }

    [Fact]
    public async Task En_attente_montre_le_beneficiaire_d_un_virement()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var beneficiaire = await c.Usine.AjouterCompteAsync("Awa", "Houénou");
        await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Virement, 250_000m, Midi, beneficiaire);

        var virement = (await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"))).Elements().Single();

        Assert.Equal(beneficiaire.NumeroCompte, UsineApi.Valeur(virement, "NumeroCompteDestination"));
        Assert.Equal("Awa Houénou", UsineApi.Valeur(virement, "ClientDestination"));
    }

    [Theory]
    [InlineData("api/transactions/en-attente")]
    [InlineData("api/transactions/decisions?depuis=2026-12-01T00:00:00Z&jusqua=2026-12-02T00:00:00Z")]
    public async Task Les_lectures_de_la_comptabilite_sont_refusees_au_guichetier(string route)
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var guichet = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "guichet.01"));

        Assert.Equal(HttpStatusCode.Forbidden, (await guichet.GetAsync(route)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guichet.GetAsync($"api/transactions/{Guid.NewGuid()}/decision")).StatusCode);
    }

    // ---------- Valider ----------

    [Fact]
    public async Task Valider_met_a_jour_les_soldes_et_enregistre_la_decision_et_le_motif()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var destination = await c.Usine.AjouterCompteAsync("Koffi", "Zinsou", 0m);
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Virement, 250_000m, destination: destination);
        const string motif = "Pièces justificatives conformes.";

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider",
            UsineApi.Xml($"<Decision><Motif>  {motif}  </Motif></Decision>"));

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("Validee", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal(motif, UsineApi.Valeur(xml, "Motif"));
        Assert.Equal(c.EmployeComptable.Id.ToString(), UsineApi.Valeur(xml, "DecideParId"));

        var base_ = await c.Usine.BaseAsync(async db => (
            await db.Transactions.AsNoTracking().SingleAsync(x => x.Id == t.Id),
            await db.Comptes.AsNoTracking().SingleAsync(x => x.Id == c.Compte.Id),
            await db.Comptes.AsNoTracking().SingleAsync(x => x.Id == destination.Id),
            await db.JournauxAudit.AsNoTracking().ToListAsync()));
        Assert.Equal(c.EmployeComptable.Id, base_.Item1.DecideParId);
        Assert.NotNull(base_.Item1.DecideLe);
        Assert.Equal(motif, base_.Item1.MotifDecision);
        Assert.Equal(750_000m, base_.Item2.Solde);
        Assert.Equal(250_000m, base_.Item3.Solde);
        Assert.Contains(base_.Item4, j => j.Motif == motif && j.Action.Contains("valider"));
    }

    [Fact]
    public async Task Valider_sans_corps_est_accepte()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("Validee", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal(900_000m, (await c.Usine.BaseAsync(db => db.Comptes.SingleAsync(x => x.Id == c.Compte.Id))).Solde);
    }

    [Fact]
    public async Task Valider_refuse_un_motif_de_plus_de_500_caracteres()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider",
            UsineApi.Xml($"<Decision><Motif>{new string('x', 501)}</Motif></Decision>"));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        Assert.Equal(StatutTransaction.EnAttente, (await c.Usine.BaseAsync(db => db.Transactions.SingleAsync(x => x.Id == t.Id))).Statut);
    }

    [Fact]
    public async Task Valider_une_transaction_inconnue_donne_404()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;

        Assert.Equal(HttpStatusCode.NotFound, (await c.Comptable.PostAsync($"api/transactions/{Guid.NewGuid()}/valider", null)).StatusCode);
    }

    // ---------- Rejeter ----------

    [Fact]
    public async Task Rejeter_enregistre_le_motif_sans_toucher_aux_soldes()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/rejeter",
            UsineApi.Xml(Corps("rejeter")));

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var base_ = await c.Usine.BaseAsync(async db => (
            await db.Transactions.AsNoTracking().SingleAsync(x => x.Id == t.Id),
            await db.Comptes.AsNoTracking().SingleAsync(x => x.Id == c.Compte.Id),
            await db.JournauxAudit.AsNoTracking().ToListAsync()));
        Assert.Equal(StatutTransaction.Rejetee, base_.Item1.Statut);
        Assert.Equal(MotifRejet, base_.Item1.MotifDecision);
        Assert.Equal(c.EmployeComptable.Id, base_.Item1.DecideParId);
        Assert.Equal(1_000_000m, base_.Item2.Solde);
        Assert.Contains(base_.Item3, j => j.Motif == MotifRejet && j.Action.Contains("rejeter"));
    }

    [Theory]
    [InlineData("<Rejet><Motif/></Rejet>")]
    [InlineData("<Rejet><Motif>trop court</Motif></Rejet>")]
    [InlineData("<Rejet><Motif>                      </Motif></Rejet>")]
    public async Task Rejeter_exige_un_motif_de_20_a_500_caracteres(string corps)
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.Comptable.PostAsync($"api/transactions/{t.Id}/rejeter", UsineApi.Xml(corps))).StatusCode);
        var trop = $"<Rejet><Motif>{new string('x', 501)}</Motif></Rejet>";
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Comptable.PostAsync($"api/transactions/{t.Id}/rejeter", UsineApi.Xml(trop))).StatusCode);
        var limite = $"<Rejet><Motif>{new string('x', 500)}</Motif></Rejet>";
        Assert.Equal(HttpStatusCode.OK, (await c.Comptable.PostAsync($"api/transactions/{t.Id}/rejeter", UsineApi.Xml(limite))).StatusCode);
    }

    // ---------- Quatre yeux et déjà traitée ----------

    [Theory]
    [InlineData("valider")]
    [InlineData("rejeter")]
    public async Task Le_saisisseur_ne_peut_ni_valider_ni_rejeter_sa_propre_operation(string action)
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.EmployeComptable);

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/{action}",
            UsineApi.Xml(Corps(action)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reponse.StatusCode);
        Assert.Equal("QuatreYeux", UsineApi.Valeur(await UsineApi.LireXmlAsync(reponse), "code"));
        Assert.Equal(StatutTransaction.EnAttente, (await c.Usine.BaseAsync(db => db.Transactions.SingleAsync(x => x.Id == t.Id))).Statut);
        Assert.Equal(1_000_000m, (await c.Usine.BaseAsync(db => db.Comptes.SingleAsync(x => x.Id == c.Compte.Id))).Solde);
    }

    [Theory]
    [InlineData("valider")]
    [InlineData("rejeter")]
    public async Task Une_transaction_deja_traitee_donne_422_deja_traitee(string action)
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi);

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/{action}",
            UsineApi.Xml(Corps(action)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reponse.StatusCode);
        Assert.Equal("DejaTraitee", UsineApi.Valeur(await UsineApi.LireXmlAsync(reponse), "code"));
    }

    [Fact]
    public async Task Une_validation_ne_peut_etre_faite_qu_une_fois_et_les_soldes_ne_bougent_pas_deux_fois()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        Assert.Equal(HttpStatusCode.OK, (await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null)).StatusCode);
        Assert.Equal(900_000m, (await c.Usine.BaseAsync(db => db.Comptes.SingleAsync(x => x.Id == c.Compte.Id))).Solde);
    }

    [Fact]
    public async Task Valider_sans_provision_est_refuse_sans_decision_ni_mouvement()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var pauvre = await c.Usine.AjouterCompteAsync("Koffi", "Zinsou", 50_000m);
        var t = await c.Usine.AjouterTransactionAsync(pauvre, c.Guichetier, TypeTransaction.Retrait, 100_000m);

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reponse.StatusCode);
        Assert.Contains("Solde insuffisant", UsineApi.Valeur(await UsineApi.LireXmlAsync(reponse), "detail"));
        var base_ = await c.Usine.BaseAsync(async db => (
            await db.Transactions.AsNoTracking().SingleAsync(x => x.Id == t.Id),
            await db.Comptes.AsNoTracking().SingleAsync(x => x.Id == pauvre.Id)));
        Assert.Equal(StatutTransaction.EnAttente, base_.Item1.Statut);
        Assert.Null(base_.Item1.DecideParId);
        Assert.Null(base_.Item1.DecideLe);
        Assert.Equal(50_000m, base_.Item2.Solde);
    }

    [Fact]
    public async Task Virement_vers_un_compte_bloque_refuse_sans_debiter_la_source()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var destination = await c.Usine.AjouterCompteAsync("Koffi", "Zinsou", 0m);
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Virement, 250_000m, destination: destination);
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Comptes.SingleAsync(x => x.Id == destination.Id)).Bloque = true;
            return await db.SaveChangesAsync();
        });

        var reponse = await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reponse.StatusCode);
        Assert.Contains("bloqué", UsineApi.Valeur(await UsineApi.LireXmlAsync(reponse), "detail"));
        var base_ = await c.Usine.BaseAsync(async db => (
            await db.Transactions.AsNoTracking().SingleAsync(x => x.Id == t.Id),
            await db.Comptes.AsNoTracking().SingleAsync(x => x.Id == c.Compte.Id),
            await db.Comptes.AsNoTracking().SingleAsync(x => x.Id == destination.Id)));
        Assert.Equal(StatutTransaction.EnAttente, base_.Item1.Statut);
        Assert.Null(base_.Item1.DecideParId);
        Assert.Equal(1_000_000m, base_.Item2.Solde);
        Assert.Equal(0m, base_.Item3.Solde);
    }

    [Fact]
    public async Task Deux_comptables_en_meme_temps_une_seule_decision_et_un_seul_mouvement()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        await c.Usine.AjouterEmployeAsync("compta.02", Role.Comptable);
        var autre = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "compta.02"));
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        var reponses = await Task.WhenAll(
            c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null),
            autre.PostAsync($"api/transactions/{t.Id}/valider", null),
            c.Comptable.PostAsync($"api/transactions/{t.Id}/rejeter", UsineApi.Xml(Corps("rejeter"))),
            autre.PostAsync($"api/transactions/{t.Id}/valider", null));

        Assert.Single(reponses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(reponses.Where(r => r.StatusCode != HttpStatusCode.OK),
            r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity }));
        var statut = (await c.Usine.BaseAsync(db => db.Transactions.AsNoTracking().SingleAsync(x => x.Id == t.Id))).Statut;
        var solde = (await c.Usine.BaseAsync(db => db.Comptes.AsNoTracking().SingleAsync(x => x.Id == c.Compte.Id))).Solde;
        Assert.Equal(statut == StatutTransaction.Validee ? 900_000m : 1_000_000m, solde);
    }

    [Fact]
    public async Task Le_statut_est_un_jeton_de_concurrence_la_decision_tardive_echoue()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);
        await using var scope = c.Usine.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StarBank.Infrastructure.Persistence.StarBankDbContext>();
        var lueAvant = await db.Transactions.SingleAsync(x => x.Id == t.Id);

        Assert.Equal(HttpStatusCode.OK, (await c.Comptable.PostAsync($"api/transactions/{t.Id}/valider", null)).StatusCode);

        lueAvant.Rejeter(c.EmployeComptable.Id, Midi, MotifRejet);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        Assert.Equal(StatutTransaction.Validee,
            (await c.Usine.BaseAsync(b => b.Transactions.AsNoTracking().SingleAsync(x => x.Id == t.Id))).Statut);
    }

    // ---------- Décisions ----------

    [Fact]
    public async Task Decisions_filtre_la_periode_les_plus_recentes_d_abord()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var avant = await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi.AddDays(-1).AddSeconds(-1));
        var debut = await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi.AddDays(-1));
        var fin = await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi.AddDays(1).AddSeconds(-1), validee: false);
        var exclu = await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi.AddDays(1));
        await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        var reponse = await c.Comptable.GetAsync(Decisions(Midi.AddDays(-1), Midi.AddDays(1)));

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var page = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("PageDecisions", page.Name.LocalName);
        Assert.Equal([fin.Id.ToString(), debut.Id.ToString()],
            page.Elements().Where(e => e.Name.LocalName == "Decision").Select(e => UsineApi.Valeur(e, "Id")));
        Assert.Equal("2", UsineApi.Valeur(page, "Total"));
        Assert.Equal("1", UsineApi.Valeur(page, "Page"));
        Assert.Equal("50", UsineApi.Valeur(page, "Taille"));
        var premiere = page.Elements().First(e => e.Name.LocalName == "Decision");
        Assert.Equal("Rejetee", UsineApi.Valeur(premiere, "Statut"));
        Assert.Equal("compta.01", UsineApi.Valeur(premiere, "DecidePar"));
        Assert.Equal("guichet.01", UsineApi.Valeur(premiere, "SaisiePar"));
        Assert.Equal("Élodie Dossou", UsineApi.Valeur(premiere, "Client"));
        Assert.Equal(Midi.AddDays(1).AddSeconds(-1), DateTime.Parse(UsineApi.Valeur(premiere, "DecideLe")!).ToUniversalTime());
        Assert.NotEqual(avant.Id, exclu.Id);
    }

    [Fact]
    public async Task Decisions_filtre_par_statut_mais_le_resume_porte_sur_la_periode_seule()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi, montant: 100_000m);
        await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi.AddHours(1), montant: 40_000m);
        await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi.AddHours(2), validee: false, montant: 900_000m);

        var page = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(
            Decisions(Midi.AddDays(-1), Midi.AddDays(1), "&statut=Rejetee&q=inconnu-nulle-part")));
        Assert.Equal("0", UsineApi.Valeur(page, "Total"));
        var resume = page.Elements().Single(e => e.Name.LocalName == "Resume");
        Assert.Equal("3", UsineApi.Valeur(resume, "Decisions"));
        Assert.Equal("2", UsineApi.Valeur(resume, "Validees"));
        Assert.Equal("1", UsineApi.Valeur(resume, "Rejetees"));
        Assert.Equal("140000", UsineApi.Valeur(resume, "MontantValide"));

        var rejetees = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(Decisions(Midi.AddDays(-1), Midi.AddDays(1), "&statut=Rejetee")));
        Assert.Equal("1", UsineApi.Valeur(rejetees, "Total"));
        Assert.Equal("3", UsineApi.Valeur(rejetees.Elements().Single(e => e.Name.LocalName == "Resume"), "Decisions"));
    }

    [Theory]
    [InlineData("elodie")]
    [InlineData("ÉLODIE dossou")]
    [InlineData("DOSSOU")]
    [InlineData("compta.01")]
    [InlineData("guichet.01")]
    public async Task Decisions_recherche_sans_casse_ni_accents(string q)
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var autre = await c.Usine.AjouterCompteAsync("Koffi", "Adjovi");
        await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi);
        await c.Usine.AjouterDecisionAsync(autre, c.Guichetier, c.EmployeComptable, Midi.AddHours(1));
        var attendu = q.Contains("compta") || q.Contains("guichet") ? "2" : "1";

        var page = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(
            Decisions(Midi.AddDays(-1), Midi.AddDays(1), "&q=" + Uri.EscapeDataString(q))));

        Assert.Equal(attendu, UsineApi.Valeur(page, "Total"));
    }

    [Fact]
    public async Task Decisions_recherche_par_reference_et_numero_de_compte()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var t = await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi);
        await c.Usine.AjouterDecisionAsync(await c.Usine.AjouterCompteAsync("Koffi", "Adjovi"), c.Guichetier, c.EmployeComptable, Midi);

        foreach (var q in new[] { t.Reference.ToLowerInvariant(), c.Compte.NumeroCompte })
        {
            var page = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(Decisions(Midi.AddDays(-1), Midi.AddDays(1), "&q=" + q)));
            Assert.Equal(t.Id.ToString(), Assert.Single(page.Elements(), e => e.Name.LocalName == "Decision").Element("Id")!.Value);
        }
    }

    [Fact]
    public async Task Decisions_pagine_apres_le_filtre()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        for (var i = 0; i < 5; i++)
            await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi.AddMinutes(i));

        var page2 = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(Decisions(Midi.AddDays(-1), Midi.AddDays(1), "&page=2&taille=2")));

        Assert.Equal("5", UsineApi.Valeur(page2, "Total"));
        Assert.Equal("2", UsineApi.Valeur(page2, "Page"));
        Assert.Equal("2", UsineApi.Valeur(page2, "Taille"));
        var dates = page2.Elements().Where(e => e.Name.LocalName == "Decision")
            .Select(e => DateTime.Parse(UsineApi.Valeur(e, "DecideLe")!).ToUniversalTime()).ToList();
        Assert.Equal([Midi.AddMinutes(2), Midi.AddMinutes(1)], dates);
        Assert.Equal("5", UsineApi.Valeur(page2.Elements().Single(e => e.Name.LocalName == "Resume"), "Decisions"));
    }

    [Theory]
    [InlineData("&taille=501")]
    [InlineData("&taille=0")]
    [InlineData("&page=0")]
    [InlineData("&statut=EnAttente")]
    [InlineData("&statut=Inconnu")]
    public async Task Decisions_refuse_les_parametres_invalides(string extra)
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;

        Assert.Equal(HttpStatusCode.BadRequest, (await c.Comptable.GetAsync(Decisions(Midi, Midi.AddDays(1), extra))).StatusCode);
    }

    [Fact]
    public async Task Decisions_borne_la_periode_a_31_jours()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;

        Assert.Equal(HttpStatusCode.OK, (await c.Comptable.GetAsync(Decisions(Midi, Midi.AddDays(31)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Comptable.GetAsync(Decisions(Midi, Midi.AddDays(31).AddSeconds(1)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Comptable.GetAsync(Decisions(Midi, Midi))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Comptable.GetAsync("api/transactions/decisions")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Comptable.GetAsync(Decisions(Midi, Midi.AddDays(1), "&taille=500"))).StatusCode);
    }

    // ---------- Décision d'une transaction ----------

    [Fact]
    public async Task Decision_d_une_transaction_decidee_est_lisible_et_404_sinon()
    {
        var c = await PreparerAsync();
        await using var _ = c.Usine;
        var decidee = await c.Usine.AjouterDecisionAsync(c.Compte, c.Guichetier, c.EmployeComptable, Midi, validee: false, motif: MotifRejet);
        var enAttente = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier);

        var reponse = await c.Comptable.GetAsync($"api/transactions/{decidee.Id}/decision");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("Rejetee", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal(MotifRejet, UsineApi.Valeur(xml, "Motif"));
        Assert.Equal("compta.01", UsineApi.Valeur(xml, "DecidePar"));

        Assert.Equal(HttpStatusCode.NotFound, (await c.Comptable.GetAsync($"api/transactions/{enAttente.Id}/decision")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.Comptable.GetAsync($"api/transactions/{Guid.NewGuid()}/decision")).StatusCode);
    }
}
