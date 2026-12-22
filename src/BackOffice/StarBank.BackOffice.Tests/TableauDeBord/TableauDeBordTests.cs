using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.TableauDeBord;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.TableauDeBord;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.TableauDeBord;

/// <summary>Mise en forme des chiffres, libellés et barres (aucun calcul dans la vue).</summary>
public class FormatTableauTests
{
    private const char Nbsp = ' ';

    private static TableauDeBordConseiller Donnees(decimal variation = 4.2m, int nouveaux = 12, int precedents = 9, int epargne = 11) =>
        new(new DateTimeOffset(2026, 12, 15, 16, 49, 0, TimeSpan.Zero), 248, 412_800_000m, variation,
            nouveaux, precedents, 18, epargne, 191, [], [], []);

    [Fact]
    public void Montants_en_millions_et_en_francs()
    {
        Assert.Equal("412,8 M", Format.Millions(412_800_000m));
        Assert.Equal("0,0 M", Format.Millions(0));
        Assert.Equal($"3{Nbsp}480{Nbsp}000 F", Format.Francs(3_480_000m));
        Assert.Equal("150 F", Format.Francs(150m));
    }

    [Fact]
    public void Date_a_l_heure_de_l_agence()
    {
        var utc = new DateTimeOffset(2026, 12, 15, 16, 49, 0, TimeSpan.Zero);
        Assert.Equal("15 décembre 2026, 17:49", Format.DateHeure(utc));
        Assert.Equal("aujourd'hui, 17:49", Format.Quand(utc, utc.AddHours(2)));
        Assert.Equal("15 décembre 2026, 17:49", Format.Quand(utc, utc.AddDays(1)));
    }

    [Theory]
    [InlineData("mois", PeriodeTableau.Mois)]
    [InlineData("trimestre", PeriodeTableau.Trimestre)]
    [InlineData("annee", PeriodeTableau.Annee)]
    [InlineData(null, PeriodeTableau.Mois)]
    [InlineData("", PeriodeTableau.Mois)]
    [InlineData("Trimestre", PeriodeTableau.Mois)]
    [InlineData("1", PeriodeTableau.Mois)]
    [InlineData("<script>", PeriodeTableau.Mois)]
    public void Periode_lue_strictement(string? valeur, PeriodeTableau attendue) =>
        Assert.Equal(attendue, FormatTableau.LirePeriode(valeur));

    [Theory]
    [InlineData("mensuel", EchelleEncours.Mensuel)]
    [InlineData("annuel", EchelleEncours.Annuel)]
    [InlineData(null, EchelleEncours.Mensuel)]
    [InlineData("ANNUEL", EchelleEncours.Mensuel)]
    public void Echelle_lue_strictement(string? valeur, EchelleEncours attendue) =>
        Assert.Equal(attendue, FormatTableau.LireEchelle(valeur));

    [Fact]
    public void Chiffres_cles_du_mois_comme_la_maquette()
    {
        var k = FormatTableau.Kpis(Donnees(), PeriodeTableau.Mois);
        Assert.Equal(["ENCOURS", "NOUVEAUX CLIENTS", "COMPTES OUVERTS", "ACCÈS EN LIGNE ACTIFS"], k.Select(x => x.Libelle));
        Assert.Equal("412,8", k[0].Valeur);
        Assert.Equal($" M{Nbsp}FCFA", k[0].Unite);
        Assert.Equal("+4,2 % ce mois", k[0].Sous);
        Assert.Equal(TendanceKpi.Hausse, k[0].Tendance);
        Assert.Equal("+3 par rapport à novembre", k[1].Sous);
        Assert.Equal(TendanceKpi.Hausse, k[1].Tendance);
        Assert.Equal("dont 11 comptes épargne", k[2].Sous);
        Assert.Equal(" / 248", k[3].Unite);
        Assert.Equal("77 % du portefeuille", k[3].Sous);
    }

    [Fact]
    public void Chiffres_cles_en_baisse_et_autres_periodes()
    {
        var baisse = FormatTableau.Kpis(Donnees(variation: -1.3m, nouveaux: 5, precedents: 8, epargne: 1), PeriodeTableau.Trimestre);
        Assert.Equal("−1,3 % ce trimestre", baisse[0].Sous);
        Assert.Equal(TendanceKpi.Alerte, baisse[0].Tendance);
        Assert.Equal("−3 par rapport au trimestre précédent", baisse[1].Sous);
        Assert.Equal(TendanceKpi.Alerte, baisse[1].Tendance);
        Assert.Equal("dont 1 compte épargne", baisse[2].Sous);

        var annee = FormatTableau.Kpis(Donnees(nouveaux: 9, precedents: 9, epargne: 0), PeriodeTableau.Annee);
        Assert.Equal("+4,2 % cette année", annee[0].Sous);
        Assert.Equal("stable par rapport à 2025", annee[1].Sous);
        Assert.Equal(TendanceKpi.Neutre, annee[1].Tendance);
        Assert.Equal("aucun compte épargne", annee[2].Sous);
    }

    [Fact]
    public void Les_liens_pointent_vers_les_vrais_ecrans_du_conseil()
    {
        var client = Guid.Parse("3b0d6c1e-0000-4000-8000-000000000231");
        Assert.Equal("/Conseil/Clients/Nouveau", VueTableauDeBord.UrlNouveauClient);
        Assert.Equal("/Conseil/AccesEnLigne",
            FormatTableau.Tache(new TacheConseiller(TypeTache.DemandesAccesEnLigne, "3 demandes", "", null)).Href);
        Assert.Equal($"/Conseil/Clients/{client}",
            FormatTableau.Tache(new TacheConseiller(TypeTache.DepotAConfirmer, "Dépôt", "", client)).Href);
        Assert.Equal("/Conseil/Comptes",
            FormatTableau.Tache(new TacheConseiller(TypeTache.DepotAConfirmer, "Dépôt", "", null)).Href);
        Assert.Equal($"/Conseil/Clients/{client}",
            FormatTableau.Tache(new TacheConseiller(TypeTache.PieceExpiree, "Pièce", "", client)).Href);
        Assert.All(new[] { TypeTache.DemandesAccesEnLigne, TypeTache.DepotAConfirmer, TypeTache.PieceExpiree, TypeTache.RendezVous },
            t => Assert.DoesNotContain("AVenir", FormatTableau.Tache(new TacheConseiller(t, "", "", null)).Href));
    }

    [Fact]
    public void Histogramme_mensuel_sur_une_echelle_ronde_la_derniere_colonne_active()
    {
        var serie = new[] { 352.4m, 366.1m, 361.0m, 378.5m, 389.2m, 396.2m, 412.8m }
            .Select((v, i) => new PointEncours(new DateOnly(2026, 6 + i, 1), v * 1_000_000m, i == 6)).ToList();
        var histo = FormatTableau.Histogramme(serie, EchelleEncours.Mensuel)!;
        var points = histo.Colonnes;

        Assert.Equal(["Juin", "Juil.", "Août", "Sept.", "Oct.", "Nov.", "Déc."], points.Select(b => b.Libelle));
        Assert.Equal("Juin 2026", points[0].LibelleComplet);
        Assert.Equal(["420\u00A0M", "400\u00A0M", "380\u00A0M", "360\u00A0M", "340\u00A0M"], histo.Graduations);
        Assert.Equal(16, points[0].Niveau);   // (352,4 − 340) / 80, arrondi
        Assert.Equal(91, points[^1].Niveau);  // (412,8 − 340) / 80
        Assert.Equal("412,8 M", points[^1].Valeur);
        Assert.Equal([false, false, false, false, false, false, true], points.Select(b => b.Active));
        Assert.Equal("0 0 700 100", histo.Cadre);
        Assert.StartsWith("M88 84L100 67V100H88Z", histo.Pentes); // du haut de juin au haut de juillet
        Assert.Null(points[0].Evolution);
        Assert.Equal("+3,9 % sur juin", points[1].Evolution);
        Assert.Equal("−1,4 % sur juil.", points[2].Evolution);
    }

    [Fact]
    public void Histogramme_annuel_fin_d_annee_puis_mois_en_cours()
    {
        var serie = new List<PointEncours>
        {
            new(new DateOnly(2025, 12, 31), 388_100_000m, false),
            new(new DateOnly(2026, 12, 15), 412_800_000m, true),
        };
        var points = FormatTableau.Histogramme(serie, EchelleEncours.Annuel)!.Colonnes;
        Assert.Equal(["2025", "2026"], points.Select(b => b.Libelle));
        Assert.Equal(["Fin 2025", "Décembre 2026"], points.Select(b => b.LibelleComplet));
    }

    [Fact]
    public void Histogramme_sans_donnees_ou_a_zero()
    {
        Assert.Null(FormatTableau.Histogramme([], EchelleEncours.Mensuel));
        var zero = FormatTableau.Histogramme([new PointEncours(new DateOnly(2026, 12, 1), 0, true)], EchelleEncours.Mensuel)!;
        Assert.Equal(0, Assert.Single(zero.Colonnes).Niveau);
        Assert.Equal("0\u00A0M", zero.Graduations[^1]);
    }

    [Fact]
    public void Activite_montant_signe_et_statut()
    {
        var quand = new DateTimeOffset(2026, 12, 15, 12, 2, 0, TimeSpan.Zero);
        var credit = FormatTableau.Activite(new("Akpédjé Houénou", "Virement reçu", "CPT-0091", 150_000m, SensOperation.Credit, StatutOperation.Validee, quand));
        Assert.Equal($"+150{Nbsp}000 F", credit.Montant);
        Assert.True(credit.Credit);
        Assert.Equal("AH", credit.Initiales);
        Assert.Equal(("Validée", StatutPastille.Ok), (credit.Statut, credit.Pastille));
        Assert.Equal("13:02", credit.Heure);

        var debit = FormatTableau.Activite(new("Sèna Agbokou", "Retrait au guichet", "CPT-0103", 45_000m, SensOperation.Debit, StatutOperation.EnAttente, quand));
        Assert.Equal($"−45{Nbsp}000 F", debit.Montant);
        Assert.False(debit.Credit);
        Assert.Equal(StatutPastille.Attente, debit.Pastille);

        var sans = FormatTableau.Activite(new("Rachidatou Bello", "Demande d'accès en ligne", null, null, SensOperation.Neutre, StatutOperation.Rejetee, quand));
        Assert.Equal(("—", "—"), (sans.Montant, sans.Compte));
        Assert.Equal(("Rejetée", StatutPastille.Erreur), (sans.Statut, sans.Pastille));
    }

    [Fact]
    public void Etat_vide_quand_le_portefeuille_n_a_aucun_client()
    {
        var vide = new TableauDeBordConseiller(DateTimeOffset.UtcNow, 0, 0, 0, 0, 0, 0, 0, 0, [], [], []);
        var vue = VueTableauDeBord.Donnees(vide, PeriodeTableau.Mois, EchelleEncours.Mensuel, "Portefeuille · X");
        Assert.Equal(EtatTableau.Vide, vue.Etat);
        Assert.All(vue.Kpis, k => Assert.Equal(("—", "pas encore de données"), (k.Valeur, k.Sous)));
    }

    [Fact]
    public void Reference_d_incident_courte()
    {
        Assert.Matches(new Regex("^INC-[0-9A-F]{4}-[0-9]{2}$"), Format.ReferenceIncident());
        Assert.NotEqual(Format.ReferenceIncident(), Format.ReferenceIncident());
    }
}

/// <summary>Remplace l'API factice : enregistre les appels, échoue à la demande.</summary>
public sealed class ApiTableauEspion(TimeProvider horloge) : ITableauDeBordApi
{
    private readonly FakeTableauDeBordApi _donnees = new(Microsoft.Extensions.Options.Options.Create(new Commun.ApiCore.Auth.DemoOptions()), horloge);
    public bool Echec { get; set; }
    public List<(Guid Conseiller, PeriodeTableau Periode, EchelleEncours Echelle)> Appels { get; } = [];

    public Task<TableauDeBordConseiller> LireAsync(Guid conseillerId, PeriodeTableau periode, EchelleEncours echelle, CancellationToken ct)
    {
        lock (Appels) Appels.Add((conseillerId, periode, echelle));
        if (Echec) throw new ApiCoreException(null, "délai dépassé");
        return _donnees.LireAsync(conseillerId, periode, echelle, ct);
    }
}

public class TableauDeBordIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    /// <summary>Texte tel que le navigateur l'affiche (les composants encodent accents et apostrophes).</summary>
    private static string Texte(string html) => WebUtility.HtmlDecode(html);

    private static async Task<HttpResponseMessage> HtmxAsync(HttpClient client, string url, bool restauration = false)
    {
        var requete = new HttpRequestMessage(HttpMethod.Get, url);
        requete.Headers.Add("HX-Request", "true");
        if (restauration) requete.Headers.Add("HX-History-Restore-Request", "true");
        return await client.SendAsync(requete);
    }

    [Fact]
    public async Task Le_conseiller_voit_son_portefeuille()
    {
        var reponse = await usine.Client(RolesApi.Conseiller).GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());

        Assert.Contains("<title>Tableau de bord · StarBank</title>", html);
        Assert.Contains("Portefeuille · A. Hounkpè", html);
        Assert.Contains("Vue d'ensemble", html);
        Assert.Contains("Votre portefeuille au ", html);
        foreach (var libelle in new[] { "ENCOURS", "NOUVEAUX CLIENTS", "COMPTES OUVERTS", "ACCÈS EN LIGNE ACTIFS" })
            Assert.Contains(libelle, html);
        Assert.Contains("+4,2 % ce mois", html);
        Assert.Contains("Encours du portefeuille", html);
        Assert.Contains("hg-col hg-col--active", html);
        Assert.Contains("À traiter aujourd'hui", html);
        Assert.Contains("3 demandes d'accès en ligne", html);
        Assert.Contains("Activité récente", html);
        Assert.Contains("Koffi Dossou", html);
        Assert.Contains("CPT-0126", html);
        Assert.Contains("En attente", html);
        Assert.Contains("value=\"mois\" class=\"seg-btn\" aria-pressed=\"true\"", html);
        Assert.Contains("value=\"mensuel\" class=\"seg-btn\" aria-pressed=\"true\"", html);
        // Copie « chargement » (affichée par la CSS pendant une requête htmx), inerte et sans id dupliqué.
        Assert.Contains("<div class=\"tdb-squelette\" inert>", html);
        Assert.Contains("Mise à jour en cours…", html);
        Assert.Contains("id=\"tdb-graphe\"", html);
        Assert.Contains("id=\"tdb-sk-graphe\"", html);
        Assert.DoesNotContain("style=", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("HX-Request", reponse.Headers.Vary);
    }

    [Fact]
    public async Task Une_requete_htmx_recoit_seulement_la_zone()
    {
        var reponse = await HtmxAsync(usine.Client(RolesApi.Conseiller), "/?periode=trimestre&echelle=annuel");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());

        Assert.DoesNotContain("<html", html);
        Assert.DoesNotContain("sb-side", html);
        Assert.DoesNotContain("tdb-squelette", html);
        Assert.Contains("Vue d'ensemble", html);
        Assert.Contains("+9,1 % ce trimestre", html);
        Assert.Contains("value=\"trimestre\" class=\"seg-btn\" aria-pressed=\"true\"", html);
        Assert.Contains("value=\"annuel\" class=\"seg-btn\" aria-pressed=\"true\"", html);
        Assert.Contains(">2021<", html);
        // Chaque formulaire garde l'autre réglage.
        Assert.Contains("name=\"echelle\" value=\"annuel\"", html);
        Assert.Contains("name=\"periode\" value=\"trimestre\"", html);
    }

    [Fact]
    public async Task Une_restauration_d_historique_recoit_la_page_entiere()
    {
        var html = Texte(await (await HtmxAsync(usine.Client(RolesApi.Conseiller), "/?periode=annee", restauration: true)).Content.ReadAsStringAsync());
        Assert.Contains("<html", html);
        Assert.Contains("sb-side", html);
        Assert.Contains("+6,4 % cette année", html);
    }

    [Fact]
    public async Task Une_valeur_inconnue_revient_au_mois_en_cours()
    {
        var html = await usine.Client(RolesApi.Conseiller).GetStringAsync("/?periode=%3Cscript%3E&echelle=x");
        Assert.Contains("+4,2 % ce mois", html);
        Assert.Contains("value=\"mois\" class=\"seg-btn\" aria-pressed=\"true\"", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public async Task Les_reglages_fonctionnent_sans_javascript()
    {
        var html = await usine.Client(RolesApi.Conseiller).GetStringAsync("/");
        Assert.Contains("<form method=\"get\" action=\"/\" hx-get=\"/\" class=\"seg\" role=\"group\" aria-label=\"Période\">", html);
        Assert.Contains("button type=\"submit\" name=\"periode\" value=\"trimestre\"", html);
        Assert.Contains("aria-label=\"Actualiser\"", html);
        Assert.Contains("hx-target=\"#tdb-contenu\"", html);
        Assert.Contains("hx-push-url=\"true\"", html);
    }

    [Fact]
    public async Task Un_visiteur_anonyme_est_renvoye_vers_la_connexion()
    {
        var reponse = await usine.Client().GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.StartsWith("/Connexion", reponse.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Un_comptable_est_renvoye_vers_son_module_sans_appel_a_l_api()
    {
        await using var u = new UsineBackOffice();
        var espion = new ApiTableauEspion(TimeProvider.System);
        u.Remplacements.Add(s => s.AddSingleton<ITableauDeBordApi>(espion));

        var reponse = await u.Client(RolesApi.Comptable).GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        var cible = reponse.Headers.Location!.OriginalString;
        Assert.NotEqual("/", cible);
        Assert.DoesNotContain("/Connexion", cible);
        Assert.Empty(espion.Appels);
    }

    [Fact]
    public async Task L_api_recoit_l_identifiant_du_conseiller_et_les_reglages()
    {
        await using var u = new UsineBackOffice();
        var espion = new ApiTableauEspion(TimeProvider.System);
        u.Remplacements.Add(s => s.AddSingleton<ITableauDeBordApi>(espion));

        await u.Client(RolesApi.Conseiller).GetStringAsync("/?periode=annee&echelle=annuel");
        var appel = Assert.Single(espion.Appels);
        Assert.Equal((AuthentificationTest.EmployeId, PeriodeTableau.Annee, EchelleEncours.Annuel), appel);
    }

    [Fact]
    public async Task Etat_vide()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatTableauDeBord"] = "vide";
        var html = Texte(await u.Client(RolesApi.Conseiller).GetStringAsync("/"));

        Assert.Contains("pas encore de données", html);
        Assert.Contains("0 FCFA", html);
        Assert.Contains("Aucun compte dans votre portefeuille pour l'instant.", html);
        Assert.Contains("href=\"/Conseil/Clients/OuvrirCompte\"", html);
        Assert.Contains("Rien à traiter", html);
        Assert.Contains("Aucune activité pour l'instant", html);
        Assert.DoesNotContain("hg-col", html);
        Assert.DoesNotContain("<table", html);
    }

    [Fact]
    public async Task Etat_erreur_avec_reference_d_incident()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatTableauDeBord"] = "erreur";
        var reponse = await u.Client(RolesApi.Conseiller).GetAsync("/?periode=trimestre");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());

        Assert.Contains("role=\"alert\"", html);
        Assert.Contains("Impossible de charger le tableau de bord", html);
        Assert.Contains("L'API Core ne répond pas (503). Vos données ne sont pas perdues.", html);
        Assert.Matches(new Regex("<span class=\"bandeau-err-ref\">INC-[0-9A-F]{4}-[0-9]{2}</span>"), html);
        Assert.Contains("href=\"/?periode=trimestre&echelle=mensuel\" class=\"bp tr\">Réessayer", html);
        Assert.Contains("Aucune mise à jour réussie depuis votre connexion", html);
        Assert.Contains("indisponible", html);
        Assert.Contains("Graphique indisponible pendant l'incident.", html);
        Assert.Contains("Liste indisponible pendant l'incident.", html);
        Assert.Contains("L'activité récente s'affichera dès que l'API Core répondra.", html);
    }

    [Fact]
    public async Task Apres_un_incident_la_derniere_mise_a_jour_reussie_est_rappelee()
    {
        await using var u = new UsineBackOffice();
        var espion = new ApiTableauEspion(TimeProvider.System);
        u.Remplacements.Add(s => s.AddSingleton<ITableauDeBordApi>(espion));
        var client = u.Client(RolesApi.Conseiller);

        await client.GetStringAsync("/");
        espion.Echec = true;
        var html = Texte(await (await HtmxAsync(client, "/")).Content.ReadAsStringAsync());

        Assert.Contains("Impossible de charger le tableau de bord", html);
        Assert.Contains("Dernière mise à jour réussie : aujourd'hui, ", html);
    }
}
