using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Comptabilite.Transactions;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ecran7Historique;

/// <summary>Paramètres de l'adresse, données factices et mise en forme, sans hôte.</summary>
public class HistoriqueVueTests
{
    private static readonly Validateur Comptable = new(AuthentificationTest.EmployeId, "compta.01");

    private static FakeTransactionsEnAttenteApi Api(string? etat = null) =>
        new(Options.Create(new DemoOptions { EtatClients = etat }), TimeProvider.System);

    private static Task<PageHistorique> ListerAsync(FakeTransactionsEnAttenteApi api, PeriodeHistorique periode = PeriodeHistorique.TrenteJours,
        FiltreDecisions filtre = FiltreDecisions.Toutes, string? texte = null, int page = 1, int taille = 500) =>
        api.ListerHistoriqueAsync(Comptable, new RechercheHistorique(periode, filtre, texte, page, taille), CancellationToken.None);

    [Theory]
    [InlineData("jour", PeriodeHistorique.Aujourdhui)]
    [InlineData("7j", PeriodeHistorique.SeptJours)]
    [InlineData("30j", PeriodeHistorique.TrenteJours)]
    [InlineData(null, PeriodeHistorique.SeptJours)]
    [InlineData("365j", PeriodeHistorique.SeptJours)]
    public void Periode_lue_strictement(string? code, PeriodeHistorique attendu) => Assert.Equal(attendu, VueHistorique.LirePeriode(code));

    [Theory]
    [InlineData("validees", FiltreDecisions.Validees)]
    [InlineData("rejetees", FiltreDecisions.Rejetees)]
    [InlineData("toutes", FiltreDecisions.Toutes)]
    [InlineData("REJETEES", FiltreDecisions.Toutes)]
    [InlineData(null, FiltreDecisions.Toutes)]
    public void Filtre_lu_strictement(string? code, FiltreDecisions attendu) => Assert.Equal(attendu, VueHistorique.LireFiltre(code));

    [Fact]
    public void Adresse_sans_les_valeurs_par_defaut()
    {
        Assert.Equal("/Comptabilite/Historique", VueHistorique.Adresse(PeriodeHistorique.SeptJours, FiltreDecisions.Toutes, null, 1));
        Assert.Equal("/Comptabilite/Historique?periode=30j&decision=rejetees&q=b%C3%A9llo%20%26&p=2",
            VueHistorique.Adresse(PeriodeHistorique.TrenteJours, FiltreDecisions.Rejetees, "béllo &", 2));
        var id = Guid.NewGuid();
        Assert.Equal($"/Comptabilite/Historique?periode=jour&detail={id}", VueHistorique.Adresse(PeriodeHistorique.Aujourdhui, FiltreDecisions.Toutes, null, 1, id));
    }

    [Theory]
    [InlineData("   ", null)]
    [InlineData("  Bello ", "Bello")]
    public void Recherche_nettoyee(string? brut, string? attendu) => Assert.Equal(attendu, VueHistorique.NettoyerRecherche(brut));

    [Fact]
    public void Recherche_tronquee_a_100_caracteres() =>
        Assert.Equal(100, VueHistorique.NettoyerRecherche(new string('a', 300))!.Length);

    [Fact]
    public async Task Historique_les_plus_recentes_d_abord_et_rien_dans_le_futur()
    {
        var h = await ListerAsync(Api());
        Assert.True(h.Total > 40);
        Assert.Equal(h.Decisions.OrderByDescending(d => d.DecideLe).Select(d => d.Id), h.Decisions.Select(d => d.Id));
        Assert.All(h.Decisions, d => Assert.True(d.DecideLe <= DateTimeOffset.UtcNow));
        Assert.All(h.Decisions, d => Assert.True(d.SaisieLe < d.DecideLe));
        Assert.Equal(h.Total, h.Resume.Decisions);
        Assert.Equal(h.Resume.Decisions, h.Resume.Validees + h.Resume.Rejetees);
        Assert.Contains(h.Decisions, d => d.Decision == DecisionTransaction.Rejeter);
    }

    [Fact]
    public async Task Toujours_le_meme_historique()
    {
        var a = await ListerAsync(Api());
        var b = await ListerAsync(Api());
        Assert.Equal(a.Decisions.Select(d => (d.Reference, d.Montant, d.Motif)), b.Decisions.Select(d => (d.Reference, d.Montant, d.Motif)));
    }

    [Fact]
    public async Task Periodes_emboitees()
    {
        var api = Api();
        var jour = await ListerAsync(api, PeriodeHistorique.Aujourdhui);
        var sept = await ListerAsync(api, PeriodeHistorique.SeptJours);
        var trente = await ListerAsync(api, PeriodeHistorique.TrenteJours);
        Assert.True(jour.Total <= sept.Total && sept.Total < trente.Total);
        var debut = FakeTransactionsEnAttenteApi.DebutPeriode(PeriodeHistorique.SeptJours, DateTimeOffset.UtcNow);
        Assert.All(sept.Decisions, d => Assert.True(d.DecideLe >= debut));
    }

    [Fact]
    public async Task Le_filtre_et_la_recherche_ne_changent_pas_le_resume()
    {
        var api = Api();
        var toutes = await ListerAsync(api);
        var rejetees = await ListerAsync(api, filtre: FiltreDecisions.Rejetees);
        Assert.Equal(toutes.Resume, rejetees.Resume);
        Assert.Equal(toutes.Resume.Rejetees, rejetees.Total);
        Assert.All(rejetees.Decisions, d => Assert.Equal(DecisionTransaction.Rejeter, d.Decision));

        // Sans tenir compte de la casse ni des accents ; aussi sur l'employé.
        var houenou = await ListerAsync(api, texte: "HOUENOU");
        Assert.NotEmpty(houenou.Decisions);
        Assert.All(houenou.Decisions, d => Assert.Equal("Akpédjé Houénou", d.Client));
        var compta2 = await ListerAsync(api, texte: "compta.02");
        Assert.All(compta2.Decisions, d => Assert.Equal("compta.02", d.DecidePar));
        Assert.Equal(0, (await ListerAsync(api, texte: "personne-de-ce-nom")).Total);
    }

    [Fact]
    public async Task Pagination_bornee()
    {
        var api = Api();
        var p1 = await ListerAsync(api, taille: 10);
        var p2 = await ListerAsync(api, page: 2, taille: 10);
        Assert.Equal(10, p1.Decisions.Count);
        Assert.Empty(p1.Decisions.Select(d => d.Id).Intersect(p2.Decisions.Select(d => d.Id)));
        var loin = await ListerAsync(api, page: 999, taille: 10);
        Assert.Equal((int)Math.Ceiling(loin.Total / 10.0), loin.Page);
    }

    [Fact]
    public async Task Une_decision_prise_entre_dans_l_historique()
    {
        var api = Api();
        var id = FakeTransactionsEnAttenteApi.IdDe(88213);
        Assert.Null(await api.LireDecisionAsync(Comptable, id, CancellationToken.None));
        await api.DeciderAsync(Comptable, id, DecisionTransaction.Rejeter, "Chèque n°3 non signé, à représenter.", CancellationToken.None);

        var jour = await ListerAsync(api, PeriodeHistorique.Aujourdhui);
        var premiere = jour.Decisions[0];
        Assert.Equal("TRX-88213", premiere.Reference);
        Assert.Equal("compta.01", premiere.DecidePar);
        Assert.Equal("conseiller.02", premiere.SaisiePar);
        Assert.Equal("Chèque n°3 non signé, à représenter.", premiere.Motif);
        Assert.Equal(premiere, await api.LireDecisionAsync(Comptable, id, CancellationToken.None));
    }

    [Fact]
    public async Task Panne_simulee()
    {
        await Assert.ThrowsAsync<ApiCoreException>(() => ListerAsync(Api("erreur")));
    }

    [Fact]
    public void Mise_en_forme_d_une_ligne_et_du_detail()
    {
        var maintenant = new DateTimeOffset(2026, 12, 18, 15, 0, 0, TimeSpan.FromHours(1));
        var d = new DecisionPassee(Guid.NewGuid(), "TRX-1", "CPT-0074", "Client", "Virement sortant", 1_200_000m, "guichet.01",
            maintenant.AddHours(-3), DecisionTransaction.Rejeter, "compta.02", maintenant.AddHours(-1), "Bénéficiaire non identifié.");
        var l = VueHistorique.Ligne(d, maintenant, "/x");
        Assert.Equal("Rejetée", l.Decision);
        Assert.Equal(StatutPastille.Erreur, l.Pastille);
        Assert.Equal("compta.02 · Aujourd'hui · 14:00", l.Par);
        Assert.Equal("1\u00A0200\u00A0000 F", l.Montant);
        var detail = VueHistorique.Detail(d, maintenant);
        Assert.Equal("DÉCISION · REJETÉE", detail.SurTitre);
        Assert.Equal("Rejetée par compta.02 · Aujourd'hui · 14:00", detail.Decision);
        Assert.Equal("guichet.01 · Aujourd'hui · 12:00", detail.Saisie);
    }

    [Theory]
    [InlineData(16, 19, "84 % des décisions")]
    [InlineData(3, 19, "16 % des décisions")]
    [InlineData(0, 0, "aucune décision")]
    public void Part_arrondie(int n, int total, string attendu) => Assert.Equal(attendu, VueHistorique.Part(n, total));
}

public class HistoriqueIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Url = "/Comptabilite/Historique";

    private async Task<string> PageAsync(string url, bool htmx = false)
    {
        var client = usine.Client(RolesApi.Comptable);
        if (htmx) client.DefaultRequestHeaders.Add("HX-Request", "true");
        var reponse = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        return WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Page_complete_sur_7_jours()
    {
        var html = await PageAsync(Url);
        Assert.Contains("<h1 class=\"sb-h1\">Historique</h1>", html);
        Assert.Contains("id=\"kpis-historique\"", html);
        Assert.DoesNotContain("hx-swap-oob", html);
        Assert.Matches("name=\"periode\" value=\"7j\" checked", html);
        Assert.Matches("name=\"decision\" value=\"toutes\" checked", html);
        Assert.Contains("sur 7 jours", html);
        Assert.Contains("Affichage 1 – 10 sur", html);
        Assert.Contains("aria-label=\"Voir le détail de TRX-", html);
        Assert.DoesNotContain("role=\"dialog\"", html);
        Assert.DoesNotContain(" style=\"", html);
        // Le menu mène ici, et l'entrée est la page courante.
        Assert.Matches("href=\"/Comptabilite/Historique\"[^>]*aria-current=\"page\"", html);
    }

    [Fact]
    public async Task Fragment_htmx_avec_les_chiffres_cles_hors_zone()
    {
        var html = await PageAsync(Url + "?periode=30j&decision=rejetees", htmx: true);
        Assert.DoesNotContain("<html", html);
        Assert.DoesNotContain("<h1", html);
        Assert.Contains("id=\"kpis-historique\"", html);
        Assert.Contains("hx-swap-oob=\"true\"", html);
        Assert.Contains("sur 30 jours", html);
        Assert.Contains("décisions correspondantes", html);
        Assert.DoesNotContain(">Validée<", html);
    }

    [Fact]
    public async Task Recherche_sans_resultat()
    {
        var html = await PageAsync(Url + "?q=personne-de-ce-nom");
        Assert.Contains("Aucune décision ne correspond", html);
        Assert.Contains("value=\"personne-de-ce-nom\"", html);
        Assert.DoesNotContain("<table", html);
    }

    [Fact]
    public async Task Fenetre_de_detail_avec_le_motif_complet()
    {
        var liste = await PageAsync(Url + "?periode=30j&decision=rejetees");
        var lien = System.Text.RegularExpressions.Regex.Match(liste, "href=\"(/Comptabilite/Historique\\?[^\"]*detail=[^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(lien);

        var html = await PageAsync(lien.Replace("&amp;", "&"));
        Assert.Contains("role=\"dialog\" aria-modal=\"true\"", html);
        Assert.Contains("DÉCISION · REJETÉE", html);
        Assert.Contains("Rejetée par compta.0", html);
        Assert.Contains("class=\"motif-complet\"", html);
        // Fermer revient à la liste filtrée.
        Assert.Contains("data-sb-fermer=\"/Comptabilite/Historique?periode=30j&decision=rejetees\"", html);

        Assert.DoesNotContain("role=\"dialog\"", await PageAsync(Url + "?detail=" + Guid.NewGuid()));
        Assert.DoesNotContain("role=\"dialog\"", await PageAsync(Url + "?detail=pas-un-guid"));
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        var reponse = await usine.Client(role).GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/AccesRefuse", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Panne_de_l_api_bandeau_et_chiffres_indisponibles()
    {
        using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var reponse = await u.Client(RolesApi.Comptable).GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("Impossible de charger l'historique", html);
        Assert.Contains("indisponible", html);
        Assert.Contains("Aucune décision n'est perdue.", html);
    }
}
