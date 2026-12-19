using System.Globalization;
using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Audit;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>GET api/conseillers/{id}/tableau-de-bord : chiffres clés, série d'encours, tâches et activités du portefeuille.</summary>
public class TableauDeBordTests
{
    private static decimal Decimal(XElement e, string nom) => decimal.Parse(e.Element(nom)!.Value, CultureInfo.InvariantCulture);
    private static int Entier(XElement e, string nom) => int.Parse(e.Element(nom)!.Value, CultureInfo.InvariantCulture);

    private static Task<HttpResponseMessage> LireAsync(HttpClient http, Employe de, string requete = "") =>
        http.GetAsync(ContexteConseil.Url(de, "tableau-de-bord") + requete);

    private static Task<XElement> TableauAsync(HttpClient http, Employe de, string requete = "") =>
        LireAsync(http, de, requete).ContinueWith(t => ContexteConseil.XmlAsync(t.Result)).Unwrap();

    private static DateTime Utc(string iso) => DateTime.SpecifyKind(DateTime.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), DateTimeKind.Utc);

    /// <summary>Contexte dont l'horloge est figée à <paramref name="maintenantUtc"/> : les tests de calendrier ne dépendent pas du jour où ils tournent.</summary>
    private static Task<ContexteConseil> ContexteAuAsync(string maintenantUtc) =>
        ContexteConseil.CreerAsync(u => u.Horloge.Fixer(new DateTimeOffset(Utc(maintenantUtc))));

    /// <summary>Début (UTC) de la période, selon le calendrier de l'agence, à la date de l'horloge de test.</summary>
    private static DateTime Debut(ContexteConseil c, string periode)
    {
        var local = c.Usine.Horloge.GetUtcNow().ToOffset(Agence.DecalageUtc);
        var mois = periode switch { "Trimestre" => (local.Month - 1) / 3 * 3 + 1, "Annee" => 1, _ => local.Month };
        return DateTime.SpecifyKind(new DateTime(local.Year, mois, 1) - Agence.DecalageUtc, DateTimeKind.Utc);
    }

    // ---------- Portée ----------

    [Fact]
    public async Task Le_tableau_est_limite_au_portefeuille_et_l_administrateur_voit_tout()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 300_000m);
        await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 900_000m);

        var deA = await TableauAsync(c.ConseilA, c.A);
        Assert.Equal(1, Entier(deA, "Clients"));
        Assert.Equal(300_000m, Decimal(deA, "Encours"));

        Assert.Equal(HttpStatusCode.Forbidden, (await LireAsync(c.ConseilA, c.B)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await LireAsync(c.Guichet, c.A)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await LireAsync(c.Compta, c.A)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LireAsync(c.Usine.ClientXml(), c.A)).StatusCode);

        var tous = await ContexteConseil.XmlAsync(await c.AdminHttp.GetAsync($"api/conseillers/{Guid.Empty}/tableau-de-bord"));
        Assert.Equal(2, Entier(tous, "Clients"));
        Assert.Equal(1_200_000m, Decimal(tous, "Encours"));
        var deB = await TableauAsync(c.AdminHttp, c.B);
        Assert.Equal(900_000m, Decimal(deB, "Encours"));
    }

    [Theory]
    [InlineData("?periode=Siecle")]
    [InlineData("?echelle=Hebdomadaire")]
    public async Task Une_periode_ou_une_echelle_inconnue_est_refusee(string requete)
    {
        await using var c = await ContexteConseil.CreerAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await LireAsync(c.ConseilA, c.A, requete)).StatusCode);
    }

    [Fact]
    public async Task Un_portefeuille_sans_client_donne_un_tableau_vide_avec_la_serie_a_zero()
    {
        await using var c = await ContexteConseil.CreerAsync();

        var xml = await TableauAsync(c.ConseilA, c.A);

        Assert.Equal(0, Entier(xml, "Clients"));
        Assert.Equal(0m, Decimal(xml, "Encours"));
        Assert.Equal(0m, Decimal(xml, "VariationEncoursPourcent"));
        Assert.Equal(12, xml.Element("SerieEncours")!.Elements().Count());
        Assert.All(xml.Element("SerieEncours")!.Elements(), p => Assert.Equal(0m, Decimal(p, "Encours")));
        Assert.Empty(xml.Element("Taches")!.Elements());
        Assert.Empty(xml.Element("Activites")!.Elements());
    }

    // ---------- Chiffres clés ----------

    /// <summary>
    /// Bornes attendues (UTC) : l'agence est à UTC+1, son mois commence donc la veille à 23 h UTC. 2026-12-31T23:30Z est déjà
    /// le 1er janvier 2027 à l'agence : nouveau mois, nouveau trimestre et nouvelle année.
    /// </summary>
    [Theory]
    [InlineData("2027-05-20T10:00:00Z", "Mois", "2027-04-30T23:00:00Z", "2027-03-31T23:00:00Z")]
    [InlineData("2027-05-20T10:00:00Z", "Trimestre", "2027-03-31T23:00:00Z", "2026-12-31T23:00:00Z")]
    [InlineData("2027-05-20T10:00:00Z", "Annee", "2026-12-31T23:00:00Z", "2025-12-31T23:00:00Z")]
    [InlineData("2026-12-31T23:30:00Z", "Mois", "2026-12-31T23:00:00Z", "2026-11-30T23:00:00Z")]
    [InlineData("2026-12-31T23:30:00Z", "Trimestre", "2026-12-31T23:00:00Z", "2026-09-30T23:00:00Z")]
    [InlineData("2026-12-31T23:30:00Z", "Annee", "2026-12-31T23:00:00Z", "2025-12-31T23:00:00Z")]
    public async Task Les_chiffres_cles_suivent_la_periode_et_la_precedente(string maintenant, string periode, string debutUtc, string precedentUtc)
    {
        await using var c = await ContexteAuAsync(maintenant);
        var debut = Utc(debutUtc);
        var precedent = Utc(precedentUtc);
        Assert.Equal(debut, Debut(c, periode));

        var (nouveau, _) = await c.AjouterClientAsync(c.A, "Nouveau", "Client", creeLe: debut); // borne incluse
        await c.AjouterCompteAsync(nouveau, TypeCompte.Epargne, ouvertLe: debut.AddMinutes(1));
        await c.AjouterClientAsync(c.A, "Veille", "Client", creeLe: debut.AddMinutes(-1)); // dernière minute de la période précédente
        await c.AjouterClientAsync(c.A, "Précédent", "Client", creeLe: precedent); // borne incluse de la période précédente
        await c.AjouterClientAsync(c.A, "Ancien", "Client", creeLe: precedent.AddMinutes(-1));
        await c.AjouterClientAsync(c.B, "Autre", "Portefeuille", creeLe: debut);
        await c.AjouterAccesAsync(nouveau);

        var xml = await TableauAsync(c.ConseilA, c.A, $"?periode={periode}");

        Assert.Equal(4, Entier(xml, "Clients"));
        Assert.Equal(1, Entier(xml, "NouveauxClients"));
        Assert.Equal(2, Entier(xml, "NouveauxClientsPeriodePrecedente"));
        Assert.Equal(2, Entier(xml, "ComptesOuverts")); // compte principal du nouveau client + son compte épargne
        Assert.Equal(1, Entier(xml, "ComptesEpargneOuverts"));
        Assert.Equal(1, Entier(xml, "AccesEnLigneActifs"));
    }

    [Fact]
    public async Task La_variation_vient_des_mouvements_executes_ou_valides_de_la_periode_comme_le_resume()
    {
        await using var c = await ContexteAuAsync("2027-05-20T10:00:00Z");
        var (_, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 1_100_000m, creeLe: c.Maintenant.AddDays(-800));
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 100_000m, c.Maintenant); // dans la période
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 40_000m, Debut(c, "Annee").AddDays(-5)); // avant l'année
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 70_000m, c.Maintenant, statut: StatutTransaction.EnAttente); // sans effet

        var mois = await TableauAsync(c.ConseilA, c.A);
        var annee = await TableauAsync(c.ConseilA, c.A, "?periode=Annee");
        var resume = await ContexteConseil.XmlAsync(await c.ConseilA.GetAsync(ContexteConseil.Url(c.A, "clients")));

        Assert.Equal(10.0m, Decimal(mois, "VariationEncoursPourcent")); // 100 000 sur 1 000 000
        Assert.Equal(10.0m, Decimal(annee, "VariationEncoursPourcent"));
        Assert.Equal(Decimal(resume.Element("Resume")!, "VariationEncoursMensuellePourcent"), Decimal(mois, "VariationEncoursPourcent"));
    }

    // ---------- Série d'encours ----------

    /// <summary>
    /// Série reconstituée à rebours, avec des mouvements placés à quelques minutes des fins de mois de l'agence (UTC+1) :
    /// M-2 un retrait, M-1 un virement reçu d'un autre portefeuille, un virement interne au client (neutre) et un dépôt en attente
    /// (sans effet), M un dépôt exécuté et un dépôt saisi en M-1 mais validé en M (daté par sa décision).
    /// </summary>
    [Theory]
    // Mi-mars : M-2 = janvier (retrait le 1er janvier à 00 h 30 de l'agence, encore le 31 décembre en UTC).
    [InlineData("2027-03-15T10:00:00Z", "2026-12-31T23:30:00Z", "2027-02-28T22:30:00Z", "2027-02-10T10:00:00Z", "2027-02-28T23:10:00Z",
        "2027-03-15", "2027-02-28", "2027-01-31", "2026-12-31", "2026-04-30")]
    // 1er janvier 00 h 30 à l'agence (31 décembre en UTC) : M = janvier, M-1 = décembre, M-2 = novembre.
    [InlineData("2026-12-31T23:30:00Z", "2026-10-31T23:15:00Z", "2026-12-31T22:45:00Z", "2026-12-05T10:00:00Z", "2026-12-31T23:05:00Z",
        "2027-01-01", "2026-12-31", "2026-11-30", "2026-10-31", "2026-02-28")]
    public async Task La_serie_mensuelle_est_reconstituee_a_rebours_depuis_les_soldes_et_les_mouvements(
        string maintenant, string retraitM2, string entreeM1, string saisieM1, string decisionM,
        string aujourdhui, string finM1, string finM2, string finM3, string premier)
    {
        await using var c = await ContexteAuAsync(maintenant);
        var (elodie, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 1_140_000m, creeLe: c.Maintenant.AddYears(-3));
        var epargne = await c.AjouterCompteAsync(elodie, TypeCompte.Epargne, solde: 10_000m, ouvertLe: c.Maintenant.AddYears(-3));
        var (_, etranger) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 500_000m, creeLe: c.Maintenant.AddYears(-3));
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 50_000m, Utc(retraitM2));
        await c.AjouterOperationAsync(etranger, TypeTransaction.Virement, 20_000m, Utc(entreeM1), compte);
        await c.AjouterOperationAsync(compte, TypeTransaction.Virement, 10_000m, Utc(entreeM1), epargne); // neutre
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 70_000m, Utc(entreeM1), statut: StatutTransaction.EnAttente);
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 100_000m, c.Maintenant);
        await c.Usine.BaseAsync(async db =>
        {
            var validee = new Transaction
            {
                Reference = "TRX-VAL001", Type = TypeTransaction.Depot, Montant = 30_000m, Libelle = "Dépôt validé", DateOperation = Utc(saisieM1),
                CompteSourceId = compte.Id, EmployeId = c.Guichetier.Id
            };
            validee.Valider(c.Comptable.Id, Utc(decisionM));
            db.Transactions.Add(validee);
            await db.SaveChangesAsync();
            return 0;
        });

        var xml = await TableauAsync(c.ConseilA, c.A);
        var points = xml.Element("SerieEncours")!.Elements().ToList();

        Assert.Equal(12, points.Count);
        Assert.Equal([premier, finM3, finM2, finM1, aujourdhui],
            new[] { points[0], points[^4], points[^3], points[^2], points[^1] }.Select(p => p.Element("Date")!.Value));
        Assert.Equal("true", points[^1].Element("EnCours")!.Value);
        Assert.All(points.Take(11), p => Assert.Equal("false", p.Element("EnCours")!.Value));
        Assert.Equal(1_150_000m, Decimal(points[^1], "Encours"));
        Assert.Equal(1_020_000m, Decimal(points[^2], "Encours")); // sans le dépôt du mois ni le dépôt validé ce mois-ci
        Assert.Equal(1_000_000m, Decimal(points[^3], "Encours")); // après le retrait, avant le virement reçu
        Assert.Equal(1_050_000m, Decimal(points[^4], "Encours")); // avant le retrait
        Assert.Equal(1_050_000m, Decimal(points[0], "Encours"));
        Assert.Equal(12.7m, Decimal(xml, "VariationEncoursPourcent")); // 130 000 sur 1 020 000
    }

    [Fact]
    public async Task La_serie_annuelle_donne_cinq_fins_d_annee_puis_aujourd_hui()
    {
        // 1er janvier 2027 à 00 h 30 à l'agence, encore 2026 en UTC.
        await using var c = await ContexteAuAsync("2026-12-31T23:30:00Z");
        var (_, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 600_000m, creeLe: c.Maintenant.AddYears(-6));
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 100_000m, Utc("2026-12-31T23:05:00Z")); // déjà 2027 à l'agence

        var points = (await TableauAsync(c.ConseilA, c.A, "?echelle=Annuel")).Element("SerieEncours")!.Elements().ToList();

        Assert.Equal(["2023-12-31", "2024-12-31", "2025-12-31", "2026-12-31", "2027-01-01"], points.Select(p => p.Element("Date")!.Value));
        Assert.Equal("true", points[^1].Element("EnCours")!.Value);
        Assert.Equal(600_000m, Decimal(points[^1], "Encours"));
        Assert.All(points.Take(4), p => Assert.Equal(500_000m, Decimal(p, "Encours")));
    }

    // ---------- Tâches ----------

    [Fact]
    public async Task Les_taches_sont_les_demandes_d_acces_en_attente_et_les_depots_a_confirmer_du_portefeuille()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (client, compte) = await c.AjouterClientAsync(c.A, "Koffi", "Dossou");
        var (autre, autreCompte) = await c.AjouterClientAsync(c.B, "Awa", "Houénou");
        await c.AjouterDemandeAsync(client, recueLe: c.Maintenant.AddDays(-3));
        await c.AjouterDemandeAsync(autre);
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Comptes.FirstAsync(x => x.Id == compte.Id)).DepotInitialAttendu = 250_000m;
            (await db.Comptes.FirstAsync(x => x.Id == autreCompte.Id)).DepotInitialAttendu = 80_000m;
            await db.SaveChangesAsync();
            return 0;
        });

        var taches = (await TableauAsync(c.ConseilA, c.A)).Element("Taches")!.Elements().ToList();

        Assert.Equal(["DemandesAccesEnLigne", "DepotAConfirmer"], taches.Select(t => t.Element("Type")!.Value));
        Assert.Equal("1 demande d'accès en ligne", taches[0].Element("Titre")!.Value);
        Assert.Equal("Plus ancienne : il y a 3 jours", taches[0].Element("Detail")!.Value);
        Assert.Null(taches[0].Element("ClientId"));
        Assert.Equal($"Dépôt à confirmer · {compte.NumeroCompte}", taches[1].Element("Titre")!.Value);
        Assert.Equal("Koffi Dossou · 250 000 F", taches[1].Element("Detail")!.Value);
        Assert.Equal(client.Id.ToString(), taches[1].Element("ClientId")!.Value);
        Assert.DoesNotContain(taches, t => t.Element("Type")!.Value is "PieceExpiree" or "RendezVous");

        var deB = (await TableauAsync(c.ConseilB, c.B)).Element("Taches")!.Elements().ToList();
        Assert.Equal(2, deB.Count);
        Assert.Equal(autre.Id.ToString(), deB[1].Element("ClientId")!.Value);
    }

    // ---------- Activités ----------

    [Fact]
    public async Task Les_activites_sont_les_dix_dernieres_transactions_du_portefeuille_avec_leur_sens_et_leur_statut()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (elodie, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 1_000_000m);
        var epargne = await c.AjouterCompteAsync(elodie, TypeCompte.Epargne, solde: 100_000m);
        var (_, deuxieme) = await c.AjouterClientAsync(c.A, "Koffi", "Zinsou", solde: 1_000_000m);
        var (_, etranger) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 1_000_000m);
        var t0 = c.Maintenant.AddHours(-10);
        await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 10_000m, t0.AddHours(1), statut: StatutTransaction.Validee);
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 20_000m, t0.AddHours(2));
        await c.AjouterOperationAsync(compte, TypeTransaction.Retrait, 30_000m, t0.AddHours(3), statut: StatutTransaction.EnAttente);
        await c.AjouterOperationAsync(compte, TypeTransaction.Virement, 40_000m, t0.AddHours(4), deuxieme); // vers un autre client du portefeuille
        await c.AjouterOperationAsync(compte, TypeTransaction.Virement, 45_000m, t0.AddHours(4.5), epargne); // entre deux comptes du même client
        await c.AjouterOperationAsync(etranger, TypeTransaction.Virement, 50_000m, t0.AddHours(5), compte); // reçu
        await c.AjouterOperationAsync(compte, TypeTransaction.Virement, 60_000m, t0.AddHours(6), etranger); // émis
        await c.AjouterOperationAsync(etranger, TypeTransaction.Retrait, 70_000m, t0.AddHours(7)); // hors portefeuille
        await c.Usine.BaseAsync(async db =>
        {
            var rejetee = new Transaction
            {
                Reference = "TRX-REJ001", Type = TypeTransaction.Retrait, Montant = 80_000m, Libelle = "Rejet", DateOperation = t0.AddHours(8),
                CompteSourceId = compte.Id, EmployeId = c.Guichetier.Id
            };
            rejetee.Rejeter(c.Comptable.Id, t0.AddHours(9), "Pièces justificatives manquantes au dossier.");
            db.Transactions.Add(rejetee);
            await db.SaveChangesAsync();
            return 0;
        });

        var activites = (await TableauAsync(c.ConseilA, c.A)).Element("Activites")!.Elements().ToList();

        Assert.Equal(8, activites.Count); // la transaction hors portefeuille n'y est pas
        Assert.Equal(["80000", "60000", "50000", "45000", "40000", "30000", "20000", "10000"], activites.Select(a => a.Element("Montant")!.Value));
        Assert.Equal(["Rejetee", "Validee", "Validee", "Validee", "Validee", "EnAttente", "Validee", "Validee"], activites.Select(a => a.Element("Statut")!.Value));
        Assert.Equal(["Debit", "Debit", "Credit", "Neutre", "Debit", "Debit", "Debit", "Credit"], activites.Select(a => a.Element("Sens")!.Value));
        Assert.Equal("Élodie Dossou", activites[0].Element("Client")!.Value);
        Assert.Equal(compte.NumeroCompte, activites[0].Element("NumeroCompte")!.Value);
        Assert.Equal("Retrait", activites[0].Element("Operation")!.Value);
        Assert.Equal("Virement", activites[2].Element("Operation")!.Value);
        Assert.Equal(compte.NumeroCompte, activites[2].Element("NumeroCompte")!.Value); // reçu : vu du compte du portefeuille

        // Vue de l'administrateur (tous les portefeuilles) : seul le virement entre comptes du même client reste neutre.
        var tous = (await ContexteConseil.XmlAsync(await c.AdminHttp.GetAsync($"api/conseillers/{Guid.Empty}/tableau-de-bord")))
            .Element("Activites")!.Elements().ToList();
        Assert.Equal(["Debit", "Debit", "Debit", "Debit", "Neutre", "Debit", "Debit", "Debit", "Credit"],
            tous.Select(a => a.Element("Sens")!.Value));
        Assert.Equal("Awa Houénou", tous[3].Element("Client")!.Value); // virement reçu par Élodie, vu de la source
    }

    [Fact]
    public async Task Les_activites_sont_limitees_a_dix()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, compte) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 1_000_000m);
        for (var i = 0; i < 13; i++)
            await c.AjouterOperationAsync(compte, TypeTransaction.Depot, 1_000m + i, c.Maintenant.AddMinutes(-60 + i));

        var activites = (await TableauAsync(c.ConseilA, c.A)).Element("Activites")!.Elements().ToList();

        Assert.Equal(10, activites.Count);
        Assert.Equal("1012", activites[0].Element("Montant")!.Value);
        Assert.Equal("1003", activites[^1].Element("Montant")!.Value);
    }

    // ---------- Audit ----------

    [Fact]
    public async Task La_consultation_est_classee_et_non_sensible_dans_l_audit()
    {
        await using var c = await ContexteConseil.CreerAsync();
        await LireAsync(c.ConseilA, c.A);

        var action = "GET api/conseillers/{id:guid}/tableau-de-bord";
        Assert.True(ClassementAudit.Connue(action));
        Assert.False(ClassementAudit.Sensible(action, "200"));
        Assert.Equal("Consultation du tableau de bord du conseiller", ClassementAudit.Libelle(action));
        Assert.Contains(await c.JournalAsync(), j => j.Action == action && j.Resultat == "200");
    }
}
