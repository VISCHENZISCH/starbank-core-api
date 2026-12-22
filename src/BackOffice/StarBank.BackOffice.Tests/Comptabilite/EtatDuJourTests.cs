using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Comptabilite.Transactions;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Comptabilite;

/// <summary>Lecture du jour, synthèses et export CSV, sans hôte.</summary>
public class EtatDuJourVueTests
{
    private static readonly Validateur Comptable = new(AuthentificationTest.EmployeId, "compta.01");
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 18, 15, 42, 0, TimeSpan.FromHours(1));
    private static readonly DateOnly Jour = new(2026, 12, 18);

    private static FakeTransactionsEnAttenteApi Api(string? etat = null) =>
        new(Options.Create(new DemoOptions { EtatClients = etat }), TimeProvider.System);

    private static DecisionPassee Decision(string operation, decimal montant, DecisionTransaction d, string par = "compta.01", string motif = "Pièces conformes au dossier.") =>
        new(Guid.NewGuid(), "TRX-1", "CPT-0074", "Client", operation, montant, "guichet.01", Maintenant.AddHours(-3), d, par, Maintenant.AddHours(-1), motif);

    [Theory]
    [InlineData("2026-12-17", "2026-12-17")]
    [InlineData("2026-11-19", "2026-11-19")]
    [InlineData("2026-11-18", "2026-12-18")] // trop ancien
    [InlineData("2026-12-19", "2026-12-18")] // futur
    [InlineData("17/12/2026", "2026-12-18")]
    [InlineData(null, "2026-12-18")]
    public void Jour_lu_dans_la_fenetre_consultable(string? code, string attendu) =>
        Assert.Equal(DateOnly.Parse(attendu), VueEtatDuJour.LireJour(code, Maintenant));

    [Fact]
    public void Navigation_entre_les_jours()
    {
        var aujourdhui = VueEtatDuJour.Depuis(new EtatDuJour(Jour, [], []), Maintenant);
        Assert.Equal("/Comptabilite/EtatDuJour?jour=2026-12-17", aujourdhui.UrlPrecedent);
        Assert.Null(aujourdhui.UrlSuivant);

        var hier = VueEtatDuJour.Depuis(new EtatDuJour(Jour.AddDays(-1), [], null), Maintenant);
        Assert.Equal("/Comptabilite/EtatDuJour", hier.UrlSuivant);

        var premier = VueEtatDuJour.Depuis(new EtatDuJour(Jour.AddDays(-29), [], null), Maintenant);
        Assert.Null(premier.UrlPrecedent);
    }

    [Fact]
    public void Histogramme_des_validations_a_partir_de_trois_operations()
    {
        List<DecisionPassee> decisions =
        [
            Decision("Retrait", 1_000_000m, DecisionTransaction.Valider),
            Decision("Virement sortant", 3_000_000m, DecisionTransaction.Valider),
            Decision("Chèque", 9_000_000m, DecisionTransaction.Rejeter, "compta.02", "Signature différente du spécimen."),
        ];
        // Deux opérations validées seulement : une décision rejetée ne compte pas.
        Assert.Null(VueEtatDuJour.Depuis(new EtatDuJour(Jour, decisions, []), Maintenant).Validations);

        decisions.Add(Decision("Dépôt d'espèces", 2_000_000m, DecisionTransaction.Valider));
        var histo = VueEtatDuJour.Depuis(new EtatDuJour(Jour, decisions, []), Maintenant).Validations!;
        Assert.Equal(["Virement sortant", "Dépôt d'espèces", "Retrait"], histo.Colonnes.Select(c => c.Libelle));
        Assert.Equal("50 % du total validé", histo.Colonnes[0].Evolution);
    }

    [Fact]
    public void Syntheses_et_chiffres_cles()
    {
        var vue = VueEtatDuJour.Depuis(new EtatDuJour(Jour,
        [
            Decision("Virement sortant", 1_200_000m, DecisionTransaction.Valider),
            Decision("Virement sortant", 800_000m, DecisionTransaction.Rejeter, "compta.02", "Signature différente du spécimen."),
            Decision("Dépôt d'espèces", 2_000_000m, DecisionTransaction.Valider, "compta.02"),
        ], []), Maintenant);

        Assert.Equal("Comptabilité · vendredi 18 décembre 2026", vue.SurTitre);
        Assert.Equal("Arrêté à 15:42 : les décisions de la journée et ce qui reste à valider.", vue.SousTitre);
        Assert.Equal(["3", "3,2", "0,8", "0"], vue.Kpis.Select(k => k.Valeur));
        Assert.Equal("2 validées · 1 rejetée", vue.Kpis[0].Sous);
        Assert.Equal("rien à valider", vue.Kpis[3].Sous);

        // Tri alphabétique en français : « Dépôt » avant « Virement ».
        Assert.Equal(["Dépôt d'espèces", "Virement sortant"], vue.ParOperation.Select(s => s.Libelle));
        var virement = vue.ParOperation[1];
        Assert.Equal((1, "1\u00A0200\u00A0000 F", 1, "800\u00A0000 F"), (virement.Validees, virement.MontantValide, virement.Rejetees, virement.MontantRejete));
        Assert.Equal("3\u00A0200\u00A0000 F", vue.Total!.MontantValide);
        Assert.Equal(["compta.01", "compta.02"], vue.ParComptable.Select(s => s.Libelle));
        Assert.Equal("1 validée · 0 rejetée", vue.ParComptable[0].Decompte);

        var rejet = Assert.Single(vue.Rejets);
        Assert.Equal("Signature différente du spécimen.", rejet.Motif);
        Assert.Equal("compta.02 · 14:42", rejet.Par);
    }

    [Fact]
    public void Jour_passe_sans_decision()
    {
        var vue = VueEtatDuJour.Depuis(new EtatDuJour(Jour.AddDays(-3), [], null), Maintenant);
        Assert.True(vue.Vide);
        Assert.Null(vue.Total);
        Assert.Equal("—", vue.Kpis[3].Valeur);
        Assert.Equal("journée close", vue.Kpis[3].Sous);
        Assert.StartsWith("Journée close", vue.SousTitre);
    }

    [Fact]
    public void Export_csv_bom_point_virgule_montants_bruts()
    {
        var octets = VueEtatDuJour.Csv(new EtatDuJour(Jour,
            [Decision("Virement sortant", 1_200_000m, DecisionTransaction.Rejeter, motif: "=HYPERLINK(\"x\")")], null));
        Assert.Equal(Encoding.UTF8.GetPreamble(), octets[..3]);
        var lignes = Encoding.UTF8.GetString(octets[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lignes.Length);
        Assert.StartsWith("Référence;Compte;Client;Opération;Montant (FCFA);", lignes[0]);
        Assert.Contains(";1200000;", lignes[1]);
        Assert.Contains(";Rejetée;compta.01;18/12/2026 14:42;", lignes[1]);
        Assert.EndsWith(";\"'=HYPERLINK(\"\"x\"\")\"", lignes[1]);
        Assert.Equal("etat-du-jour-2026-12-18.csv", VueEtatDuJour.NomFichierCsv(Jour));
    }

    [Fact]
    public async Task Fake_une_journee_dans_l_ordre_et_les_attentes_aujourd_hui_seulement()
    {
        var api = Api();
        var aujourdhui = VueEtatDuJour.Aujourdhui(DateTimeOffset.UtcNow);
        var hier = await api.LireEtatDuJourAsync(Comptable, aujourdhui.AddDays(-1), CancellationToken.None);
        Assert.Null(hier.EnAttente);
        Assert.Equal(hier.Decisions.OrderBy(d => d.DecideLe).Select(d => d.Id), hier.Decisions.Select(d => d.Id));
        Assert.All(hier.Decisions, d => Assert.Equal(aujourdhui.AddDays(-1), VueEtatDuJour.Aujourdhui(d.DecideLe)));

        var jour = await api.LireEtatDuJourAsync(Comptable, aujourdhui, CancellationToken.None);
        Assert.Equal(4, jour.EnAttente!.Count);

        await api.DeciderAsync(Comptable, FakeTransactionsEnAttenteApi.IdDe(88207), DecisionTransaction.Valider, "Pièces conformes au dossier.", CancellationToken.None);
        jour = await api.LireEtatDuJourAsync(Comptable, aujourdhui, CancellationToken.None);
        Assert.Equal(3, jour.EnAttente!.Count);
        Assert.Equal("TRX-88207", jour.Decisions[^1].Reference);
    }

    private static EspecesGuichet Especes() => new(1, 100_000m, 1, 30_000m,
    [
        new("GUI-2", "CPT-0091", "Élodie Dossou", "Retrait", 30_000m, "guichet.01", Maintenant.AddHours(-1)),
        new("GUI-1", "CPT-0091", "Élodie Dossou", "Dépôt", 100_000m, "guichet.01", Maintenant.AddHours(-3)),
    ]);

    [Fact]
    public void Les_especes_du_guichet_ont_leur_section_avec_totaux_et_liste()
    {
        var vue = VueEtatDuJour.Depuis(new EtatDuJour(Jour, [Decision("Virement sortant", 1_200_000m, DecisionTransaction.Valider)], [], Especes()), Maintenant);

        var e = vue.Especes!;
        Assert.Equal(("1 dépôt", "100\u00A0000 F", "1 retrait", "30\u00A0000 F"), (e.Depots, e.MontantDepots, e.Retraits, e.MontantRetraits));
        Assert.Equal(["GUI-2", "GUI-1"], e.Operations.Select(o => o.Reference));
        Assert.Equal(("14:42", "Retrait", false, "guichet.01"), (e.Operations[0].Heure, e.Operations[0].Operation, e.Operations[0].Credit, e.Operations[0].Par));
        Assert.True(e.Operations[1].Credit);
        // Les espèces exécutées ne sont pas des décisions : elles ne changent ni les chiffres clés ni les synthèses.
        Assert.Equal("1", vue.Kpis[0].Valeur);
        Assert.Single(vue.ParOperation);
    }

    [Fact]
    public void Sans_decision_mais_avec_des_especes_la_journee_reste_exportable()
    {
        var avecEspeces = VueEtatDuJour.Depuis(new EtatDuJour(Jour, [], [], Especes()), Maintenant);
        var sansRien = VueEtatDuJour.Depuis(new EtatDuJour(Jour, [], [], new EspecesGuichet(0, 0, 0, 0, [])), Maintenant);

        Assert.True(avecEspeces.Vide);
        Assert.True(avecEspeces.PeutExporter);
        Assert.False(sansRien.PeutExporter);
        Assert.Null(VueEtatDuJour.Depuis(new EtatDuJour(Jour, [], []), Maintenant).Especes);
    }

    [Fact]
    public void Export_csv_inclut_les_especes_executees_sans_decideur_ni_motif()
    {
        var octets = VueEtatDuJour.Csv(new EtatDuJour(Jour,
            [Decision("Virement sortant", 1_200_000m, DecisionTransaction.Valider)], null, Especes()));

        var lignes = Encoding.UTF8.GetString(octets[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lignes.Length); // en-têtes, une décision, deux espèces (la plus ancienne d'abord)
        Assert.StartsWith("GUI-1;CPT-0091;Élodie Dossou;Dépôt;100000;guichet.01;18/12/2026 12:42;Exécutée sans validation;;;", lignes[2]);
        Assert.StartsWith("GUI-2;CPT-0091;Élodie Dossou;Retrait;30000;guichet.01;18/12/2026 14:42;Exécutée sans validation;;;", lignes[3]);
    }

    [Fact]
    public async Task Fake_donne_des_especes_executees_dont_les_totaux_sont_coherents()
    {
        var etat = await Api().LireEtatDuJourAsync(Comptable, VueEtatDuJour.Aujourdhui(DateTimeOffset.UtcNow).AddDays(-1), CancellationToken.None);

        var e = etat.Especes!;
        Assert.NotEmpty(e.Operations);
        Assert.Equal(e.Operations.Count(o => o.Operation == "Dépôt"), e.Depots);
        Assert.Equal(e.Operations.Where(o => o.Operation == "Retrait").Sum(o => o.Montant), e.MontantRetraits);
    }

    [Fact]
    public async Task Panne_simulee() =>
        await Assert.ThrowsAsync<ApiCoreException>(() => Api("erreur").LireEtatDuJourAsync(Comptable, Jour, CancellationToken.None));
}

public class EtatDuJourIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Url = "/Comptabilite/EtatDuJour";

    private static string Hier => VueEtatDuJour.Aujourdhui(DateTimeOffset.UtcNow).AddDays(-1).ToString("yyyy-MM-dd");

    private async Task<string> PageAsync(string url)
    {
        var reponse = await usine.Client(RolesApi.Comptable).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        return WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Page_du_jour()
    {
        var html = await PageAsync(Url);
        Assert.Contains("<h1 class=\"sb-h1\">État du jour</h1>", html);
        Assert.Contains("Arrêté à ", html);
        Assert.Contains("EN ATTENTE", html);
        Assert.Contains("aria-label=\"Jour précédent\"", html);
        Assert.DoesNotContain("aria-label=\"Jour suivant\"", html);
        Assert.DoesNotContain(" style=\"", html);
        // Le raccourci mène ici.
        Assert.Contains("href=\"/Comptabilite/EtatDuJour\"", html);
    }

    [Fact]
    public async Task Jour_passe_avec_syntheses_et_export()
    {
        // Le dimanche n'a aucune décision : on remonte jusqu'à un jour ouvré.
        var jour = VueEtatDuJour.Aujourdhui(DateTimeOffset.UtcNow).AddDays(-1);
        if (jour.DayOfWeek == DayOfWeek.Sunday) jour = jour.AddDays(-1);
        var code = jour.ToString("yyyy-MM-dd");

        var html = await PageAsync(Url + "?jour=" + code);
        Assert.Contains("Journée close", html);
        Assert.Contains("Par opération", html);
        Assert.Contains("<tfoot>", html);
        Assert.Contains("Par comptable", html);
        Assert.Contains("Rejets du jour", html);
        Assert.Contains($"href=\"/Comptabilite/EtatDuJour?handler=Csv&jour={code}\"", html.Replace("&amp;", "&"));
        Assert.Contains("aria-label=\"Jour suivant\"", html);
    }

    [Fact]
    public async Task Telechargement_csv()
    {
        var reponse = await usine.Client(RolesApi.Comptable).GetAsync($"{Url}?handler=Csv&jour={Hier}");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Equal("text/csv", reponse.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"etat-du-jour-{Hier}.csv", reponse.Content.Headers.ContentDisposition!.FileNameStar);
        Assert.Contains("no-store", reponse.Headers.CacheControl!.ToString());
        var texte = Encoding.UTF8.GetString(await reponse.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("\uFEFFRéférence;", texte);
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        foreach (var url in new[] { Url, Url + "?handler=Csv" })
        {
            var reponse = await usine.Client(role).GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
            Assert.Equal("/AccesRefuse", reponse.Headers.Location!.OriginalString);
        }
    }

    [Fact]
    public async Task Panne_bandeau_et_export_renvoye_vers_la_page()
    {
        using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var client = u.Client(RolesApi.Comptable);
        var html = WebUtility.HtmlDecode(await (await client.GetAsync(Url)).Content.ReadAsStringAsync());
        Assert.Contains("Impossible de charger l'état du jour", html);
        Assert.DoesNotContain("Télécharger (CSV)", html);

        var export = await client.GetAsync($"{Url}?handler=Csv&jour={Hier}");
        Assert.Equal(HttpStatusCode.Redirect, export.StatusCode);
        Assert.Equal($"{Url}?jour={Hier}", export.Headers.Location!.OriginalString);
    }
}
