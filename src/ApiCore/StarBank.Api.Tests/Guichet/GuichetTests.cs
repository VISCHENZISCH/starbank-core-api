using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Guichet;

public class GuichetTests
{
    private static async Task AssertRefusAsync(HttpResponseMessage reponse, string code)
    {
        var (statut, c, detail) = await OutilsGuichet.RefusAsync(reponse);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, statut);
        Assert.Equal(code, c);
        Assert.False(string.IsNullOrWhiteSpace(detail));
    }

    private static decimal Dec(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    // ---------- Caisse ----------

    [Fact]
    public async Task La_caisse_est_non_ouverte_tant_qu_elle_n_a_pas_ete_ouverte()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        var reponse = await c.Guichet.GetAsync("api/guichet/caisse");

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("NonOuverte", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal("0", UsineApi.Valeur(xml, "FondsOuverture"));
        Assert.Null(xml.Element("OuverteLe"));
        Assert.Empty(xml.Element("Operations")!.Elements());
        var attendu = DateOnly.FromDateTime(c.Usine.Horloge.GetUtcNow().ToOffset(TimeSpan.FromHours(1)).DateTime);
        Assert.Equal(attendu.ToString("yyyy-MM-dd"), UsineApi.Valeur(xml, "Jour"));
    }

    [Fact]
    public async Task Ouvrir_la_caisse_enregistre_le_fonds_et_ne_se_refait_pas_le_meme_jour()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        var reponse = await c.OuvrirAsync(5_000_000m);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("Ouverte", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal("5000000", UsineApi.Valeur(xml, "FondsOuverture"));
        Assert.Equal(c.Usine.Horloge.GetUtcNow().UtcDateTime, DateTime.Parse(UsineApi.Valeur(xml, "OuverteLe")!).ToUniversalTime());
        Assert.Null(xml.Element("ClotureeLe"));

        await AssertRefusAsync(await c.OuvrirAsync(1m), "CaisseDejaOuverte");
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("100000001")]
    [InlineData("10.555")]
    public async Task Le_fonds_d_ouverture_hors_bornes_est_refuse_en_400(string fonds)
    {
        await using var c = await ContexteGuichet.CreerAsync();

        var reponse = await c.Guichet.PostAsync("api/guichet/caisse/ouvrir",
            UsineApi.Xml($"<OuvertureCaisse><FondsOuverture>{fonds}</FondsOuverture></OuvertureCaisse>"));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100_000_000)]
    public async Task Le_fonds_peut_etre_nul_ou_egal_au_maximum(int fonds)
    {
        await using var c = await ContexteGuichet.CreerAsync();

        Assert.Equal(HttpStatusCode.OK, (await c.OuvrirAsync(fonds)).StatusCode);
    }

    [Fact]
    public async Task Cloturer_sans_caisse_ouverte_est_refuse()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        var reponse = await c.Guichet.PostAsync("api/guichet/caisse/cloturer",
            UsineApi.Xml("<ClotureCaisse><EspecesComptees>0</EspecesComptees></ClotureCaisse>"));

        await AssertRefusAsync(reponse, "CaisseFermee");
    }

    [Fact]
    public async Task Cloturer_enregistre_les_especes_comptees_puis_ferme_definitivement_la_journee()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        const string corps = "<ClotureCaisse><EspecesComptees>4800000</EspecesComptees></ClotureCaisse>";

        var reponse = await c.Guichet.PostAsync("api/guichet/caisse/cloturer", UsineApi.Xml(corps));

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("Cloturee", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal("4800000", UsineApi.Valeur(xml, "EspecesComptees"));
        Assert.NotNull(xml.Element("ClotureeLe"));

        await AssertRefusAsync(await c.Guichet.PostAsync("api/guichet/caisse/cloturer", UsineApi.Xml(corps)), "CaisseCloturee");
        await AssertRefusAsync(await c.OuvrirAsync(), "CaisseDejaOuverte");
        await AssertRefusAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m), "CaisseFermee");
    }

    /// <summary>Caisse ouverte la veille avec un dépôt, puis oubliée.</summary>
    private static async Task<(ContexteGuichet Contexte, string Veille)> OublierAsync()
    {
        var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync(1_000_000m);
        Assert.Equal(HttpStatusCode.Created, (await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m)).StatusCode);
        var veille = UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse")), "Jour")!;
        c.Usine.Horloge.Avancer(TimeSpan.FromDays(1));
        var client = c.Usine.ClientXml(await c.Usine.ConnexionCompleteAsync("guichet.01"));
        c.Guichet.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        return (c, veille);
    }

    private static StringContent ClotureTardive(string jour, string? motif) =>
        UsineApi.Xml($"<ClotureCaisse><EspecesComptees>1000000</EspecesComptees><Jour>{jour}</Jour>{(motif is null ? "" : $"<Motif>{motif}</Motif>")}</ClotureCaisse>");

    [Fact]
    public async Task Une_caisse_oubliee_se_cloture_avant_d_en_ouvrir_une_nouvelle()
    {
        var (c, veille) = await OublierAsync();
        await using var _ = c;
        const string motif = "Oubli de clôture hier soir, espèces recomptées ce matin.";

        await AssertRefusAsync(await c.OuvrirAsync(), "AncienneCaisseOuverte");
        Assert.Equal(veille, UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse")), "AncienneOuverte"));

        var reponse = await c.Guichet.PostAsync("api/guichet/caisse/cloturer", ClotureTardive(veille, motif));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal((veille, "Cloturee"), (UsineApi.Valeur(xml, "Jour"), UsineApi.Valeur(xml, "Statut")));
        // Fonds + dépôt de la veille : les opérations du bon jour.
        Assert.Equal(1_010_000m, decimal.Parse(UsineApi.Valeur(xml, "EspecesAttenduesCloture")!, System.Globalization.CultureInfo.InvariantCulture));

        await AssertRefusAsync(await c.Guichet.PostAsync("api/guichet/caisse/cloturer", ClotureTardive(veille, motif)), "CaisseCloturee");
        await c.OuvrirEtVerifierAsync();
        Assert.Null(UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse")), "AncienneOuverte"));

        // Le motif et le jour se retrouvent dans le journal d'audit, lu par un administrateur.
        await c.Usine.AjouterEmployeAsync("admin.01", StarBank.Domain.Enums.Role.Administrateur);
        var admin = c.Usine.ClientXml(await c.Usine.ConnexionCompleteAsync("admin.01"));
        var journal = await UsineApi.LireXmlAsync(await admin.GetAsync("api/audit?q=cloturer"));
        var entree = Assert.Single(journal.Elements("EntreeAudit"), e => UsineApi.Valeur(e, "Resultat") == "200");
        Assert.Equal(motif, UsineApi.Valeur(entree, "Motif"));
        Assert.Contains("caisse du " + veille, UsineApi.Valeur(entree, "Ressource"));
        Assert.All((await UsineApi.LireXmlAsync(await admin.GetAsync("api/audit?q=connexion"))).Elements("EntreeAudit"), e => Assert.Null(e.Element("Motif")));
    }

    [Fact]
    public async Task Une_cloture_tardive_exige_un_motif_et_un_jour_valable()
    {
        var (c, veille) = await OublierAsync();
        await using var _ = c;

        foreach (var (jour, motif) in new (string, string?)[] { (veille, null), (veille, "trop court"), ("hier", OutilsGuichet.MotifLong) })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.Guichet.PostAsync("api/guichet/caisse/cloturer", ClotureTardive(jour, motif))).StatusCode);
        await AssertRefusAsync(await c.Guichet.PostAsync("api/guichet/caisse/cloturer", ClotureTardive("2020-01-01", OutilsGuichet.MotifLong)), "CaisseFermee");
        await AssertRefusAsync(await c.OuvrirAsync(), "AncienneCaisseOuverte");
    }

    [Fact]
    public async Task Les_especes_comptees_negatives_sont_refusees_en_400()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.Guichet.PostAsync("api/guichet/caisse/cloturer",
            UsineApi.Xml("<ClotureCaisse><EspecesComptees>-5</EspecesComptees></ClotureCaisse>"));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Un_jour_passe_sans_caisse_est_non_ouvert_et_chaque_guichetier_ne_voit_que_sa_caisse()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        await c.Usine.AjouterEmployeAsync("guichet.02", Role.Guichetier);
        var autre = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "guichet.02"));

        var passe = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse?jour=2020-01-15"));
        var autreCaisse = await UsineApi.LireXmlAsync(await autre.GetAsync("api/guichet/caisse"));

        Assert.Equal("NonOuverte", UsineApi.Valeur(passe, "Statut"));
        Assert.Equal("2020-01-15", UsineApi.Valeur(passe, "Jour"));
        Assert.Equal("NonOuverte", UsineApi.Valeur(autreCaisse, "Statut"));
    }

    [Fact]
    public async Task La_liste_des_operations_ne_garde_que_celles_du_jour_de_l_agence_UTC_plus_1()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        var jour = DateOnly.FromDateTime(c.Usine.Horloge.GetUtcNow().ToOffset(TimeSpan.FromHours(1)).DateTime);
        var debut = DateTime.SpecifyKind(jour.ToDateTime(TimeOnly.MinValue).AddHours(-1), DateTimeKind.Utc);
        var veille = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Depot, 5_000m, debut.AddMinutes(-1));
        var jourJ = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Depot, 6_000m, debut);
        var demain = await c.Usine.AjouterTransactionAsync(c.Compte, c.Guichetier, TypeTransaction.Depot, 7_000m, debut.AddDays(1));

        var xml = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse"));

        var references = xml.Element("Operations")!.Elements().Select(e => UsineApi.Valeur(e, "Reference")).ToList();
        Assert.Equal([jourJ.Reference], references);
        Assert.DoesNotContain(veille.Reference, references);
        Assert.DoesNotContain(demain.Reference, references);
    }

    // ---------- Opérations : seuil ----------

    [Fact]
    public async Task Un_depot_sous_le_seuil_est_execute_immediatement()
    {
        await using var c = await ContexteGuichet.CreerAsync(2_000_000m);
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 250_000m);

        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("ResultatOperation", xml.Name.LocalName);
        Assert.Equal("Executee", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal("2250000", UsineApi.Valeur(xml, "NouveauSolde"));
        Assert.Equal(2_250_000m, await c.SoldeAsync());

        var transaction = await c.Usine.BaseAsync(db => db.Transactions.AsNoTracking().SingleAsync());
        Assert.Equal(UsineApi.Valeur(xml, "Reference"), transaction.Reference);
        Assert.Equal(StatutTransaction.Executee, transaction.Statut);
        Assert.Equal("Dépôt d'espèces", transaction.Libelle);
        Assert.Null(transaction.DecideLe);
        Assert.Null(transaction.DecideParId);
        Assert.NotNull(transaction.CaisseId);
    }

    [Fact]
    public async Task Un_montant_egal_au_seuil_est_execute_sans_motif()
    {
        await using var c = await ContexteGuichet.CreerAsync(3_000_000m);
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_000_000m, piece: ContexteGuichet.NumeroPiece);

        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("Executee", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal("2000000", UsineApi.Valeur(xml, "NouveauSolde"));
        Assert.Equal(2_000_000m, await c.SoldeAsync());
    }

    [Fact]
    public async Task Au_dela_du_seuil_l_operation_attend_un_comptable_sans_mouvement_de_fonds()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_500_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece);

        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("EnAttente", UsineApi.Valeur(xml, "Statut"));
        Assert.Equal("5000000", UsineApi.Valeur(xml, "NouveauSolde"));
        Assert.Equal(5_000_000m, await c.SoldeAsync());
        var transaction = await c.Usine.BaseAsync(db => db.Transactions.AsNoTracking().SingleAsync());
        Assert.Equal(StatutTransaction.EnAttente, transaction.Statut);
        Assert.Equal(OutilsGuichet.MotifLong, transaction.MotifSaisie);
        Assert.Equal("Retrait d'espèces", transaction.Libelle);
    }

    [Fact]
    public async Task L_operation_en_attente_apparait_chez_le_comptable_qui_la_valide_puis_le_solde_bouge()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();
        var resultat = await UsineApi.LireXmlAsync(
            await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_500_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece));
        var reference = UsineApi.Valeur(resultat, "Reference");

        var attente = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"));
        var ligne = Assert.Single(attente.Elements());
        Assert.Equal(reference, UsineApi.Valeur(ligne, "Reference"));
        Assert.Equal("Retrait", UsineApi.Valeur(ligne, "Type"));
        Assert.Equal("guichet.01", UsineApi.Valeur(ligne, "SaisiePar"));
        Assert.Equal(OutilsGuichet.MotifLong, UsineApi.Valeur(ligne, "MotifSaisie")); // le comptable lit le motif du guichetier
        Assert.Equal("Retrait d'espèces", UsineApi.Valeur(ligne, "Libelle"));

        var id = UsineApi.Valeur(ligne, "Id");
        var validation = await c.Comptable.PostAsync($"api/transactions/{id}/valider", null);
        Assert.Equal(HttpStatusCode.OK, validation.StatusCode);
        Assert.Equal(3_500_000m, await c.SoldeAsync());

        var caisse = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse"));
        var operation = Assert.Single(caisse.Element("Operations")!.Elements());
        Assert.Equal("Validee", UsineApi.Valeur(operation, "Statut"));
    }

    [Fact]
    public async Task Une_operation_rejetee_montre_son_motif_de_rejet_dans_la_caisse()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();
        await c.OperationAsync(Guid.NewGuid(), "Depot", 2_000_000m, OutilsGuichet.MotifLong);
        var attente = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"));
        var id = UsineApi.Valeur(attente.Elements().Single(), "Id");

        await c.Comptable.PostAsync($"api/transactions/{id}/rejeter",
            UsineApi.Xml("<Rejet><Motif>Origine des fonds non justifiée au dossier.</Motif></Rejet>"));

        var caisse = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse"));
        var operation = Assert.Single(caisse.Element("Operations")!.Elements());
        Assert.Equal("Rejetee", UsineApi.Valeur(operation, "Statut"));
        Assert.Equal(OutilsGuichet.MotifLong, UsineApi.Valeur(operation, "Motif"));
        Assert.Equal("Origine des fonds non justifiée au dossier.", UsineApi.Valeur(operation, "MotifRejet"));
        Assert.Equal(5_000_000m, await c.SoldeAsync());
    }

    [Fact]
    public async Task Une_operation_executee_n_entre_pas_dans_la_comptabilite()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        await c.OperationAsync(Guid.NewGuid(), "Depot", 50_000m);
        var maintenant = c.Usine.Horloge.GetUtcNow();
        string Iso(DateTimeOffset d) => Uri.EscapeDataString(d.ToString("o"));

        var attente = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"));
        var decisions = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync(
            $"api/transactions/decisions?depuis={Iso(maintenant.AddDays(-2))}&jusqua={Iso(maintenant.AddDays(2))}"));

        Assert.Empty(attente.Elements());
        Assert.Equal("0", UsineApi.Valeur(decisions, "Total"));
    }

    [Fact]
    public async Task La_caisse_liste_les_operations_les_plus_recentes_d_abord()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        var premiere = UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m, "Petit dépôt")), "Reference");
        c.Usine.Horloge.Avancer(TimeSpan.FromMinutes(5));
        var seconde = UsineApi.Valeur(await UsineApi.LireXmlAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 20_000m)), "Reference");

        var caisse = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/caisse"));

        var operations = caisse.Element("Operations")!.Elements().ToList();
        Assert.Equal([seconde, premiere], operations.Select(o => UsineApi.Valeur(o, "Reference")));
        Assert.Equal("Élodie Dossou", UsineApi.Valeur(operations[0], "Titulaire"));
        Assert.Equal(c.Compte.NumeroCompte, UsineApi.Valeur(operations[0], "NumeroCompte"));
        Assert.Equal("Depot", UsineApi.Valeur(operations[0], "Sens"));
        Assert.Equal("Executee", UsineApi.Valeur(operations[0], "Statut"));
        Assert.Null(operations[0].Element("Motif"));
        Assert.Equal("Petit dépôt", UsineApi.Valeur(operations[1], "Motif"));
    }

    // ---------- Idempotence ----------

    [Fact]
    public async Task Rejouer_la_meme_cle_renvoie_le_meme_resultat_en_200_sans_second_mouvement()
    {
        await using var c = await ContexteGuichet.CreerAsync(1_000_000m);
        await c.OuvrirEtVerifierAsync();
        var cle = Guid.NewGuid();

        var premier = await c.OperationAsync(cle, "Depot", 100_000m);
        var rejeu = await c.OperationAsync(cle, "Depot", 100_000m);

        Assert.Equal(HttpStatusCode.Created, premier.StatusCode);
        Assert.Equal(HttpStatusCode.OK, rejeu.StatusCode);
        var a = await UsineApi.LireXmlAsync(premier);
        var b = await UsineApi.LireXmlAsync(rejeu);
        Assert.Equal(UsineApi.Valeur(a, "Reference"), UsineApi.Valeur(b, "Reference"));
        Assert.Equal("Executee", UsineApi.Valeur(b, "Statut"));
        Assert.Equal("1100000", UsineApi.Valeur(b, "NouveauSolde"));
        Assert.Equal(1_100_000m, await c.SoldeAsync());
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    [Fact]
    public async Task Une_cle_deja_prise_par_un_autre_employe_est_refusee()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        var cle = Guid.NewGuid();
        await c.OperationAsync(cle, "Depot", 100_000m);
        await c.Usine.AjouterEmployeAsync("guichet.02", Role.Guichetier);
        var autre = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "guichet.02"));

        var reponse = await c.OperationAsync(cle, "Depot", 100_000m, client: autre);

        await AssertRefusAsync(reponse, "CleUtilisee");
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    // ---------- Opérations : refus ----------

    [Fact]
    public async Task Sans_caisse_ouverte_l_operation_est_refusee()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        await AssertRefusAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m), "CaisseFermee");
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    [Theory]
    [InlineData("999", "Depot")]
    [InlineData("50000001", "Depot")]
    [InlineData("10000.555", "Depot")]
    [InlineData("10000", "Virement")]
    public async Task Montant_ou_sens_invalide_est_refuse_en_400(string montant, string sens)
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), sens, Dec(montant));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Trop court")]
    public async Task Au_dela_du_seuil_le_motif_de_20_a_500_caracteres_est_obligatoire(string? motif)
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 1_000_001m, motif);

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    [Fact]
    public async Task Un_motif_de_plus_de_500_caracteres_est_refuse_meme_sous_le_seuil()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m, new string('x', 501));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Le_motif_est_inscrit_au_journal_d_audit_et_jamais_le_numero_de_piece()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_200_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece);

        var journal = await c.Usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().ToListAsync());
        Assert.Contains(journal, j => j.Action.Contains("api/guichet/operations") && j.Motif == OutilsGuichet.MotifLong);
        Assert.DoesNotContain(journal, j => (j.Ressource + j.Action + j.Motif).Contains(ContexteGuichet.NumeroPiece));
    }

    [Fact]
    public async Task Un_compte_inconnu_est_introuvable()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m, numeroCompte: "SB00000000000000");

        Assert.Equal(HttpStatusCode.NotFound, reponse.StatusCode);
    }

    [Fact]
    public async Task Un_compte_bloque_refuse_depot_et_retrait()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Comptes.SingleAsync(x => x.Id == c.Compte.Id)).Bloque = true;
            return await db.SaveChangesAsync();
        });

        await AssertRefusAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m), "CompteBloque");
        await AssertRefusAsync(
            await c.OperationAsync(Guid.NewGuid(), "Retrait", 10_000m, piece: ContexteGuichet.NumeroPiece), "CompteBloque");
    }

    [Fact]
    public async Task Un_retrait_au_dela_du_solde_est_refuse_sous_comme_au_dela_du_seuil()
    {
        await using var c = await ContexteGuichet.CreerAsync(500_000m);
        await c.OuvrirEtVerifierAsync();

        await AssertRefusAsync(
            await c.OperationAsync(Guid.NewGuid(), "Retrait", 600_000m, piece: ContexteGuichet.NumeroPiece), "SoldeInsuffisant");
        await AssertRefusAsync(
            await c.OperationAsync(Guid.NewGuid(), "Retrait", 1_500_000m, OutilsGuichet.MotifLong, ContexteGuichet.NumeroPiece), "SoldeInsuffisant");
        Assert.Equal(500_000m, await c.SoldeAsync());
        Assert.Equal(0, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
    }

    // ---------- Pièce ----------

    [Fact]
    public async Task Un_retrait_sans_piece_est_refuse_en_400()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 10_000m);

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Theory]
    [InlineData("AB123456")]
    [InlineData("  ab 12-34 56 ")]
    public async Task Une_piece_conforme_est_acceptee_apres_normalisation(string numero)
    {
        await using var c = await ContexteGuichet.CreerAsync(500_000m);
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 100_000m, piece: numero);

        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        Assert.Equal(400_000m, await c.SoldeAsync());
    }

    [Fact]
    public async Task Une_piece_dont_le_numero_differe_est_non_conforme()
    {
        await using var c = await ContexteGuichet.CreerAsync(500_000m);
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 100_000m, piece: "AB123457");

        await AssertRefusAsync(reponse, "PieceNonConforme");
        Assert.Equal(500_000m, await c.SoldeAsync());
    }

    [Fact]
    public async Task Une_piece_d_un_autre_type_est_non_conforme()
    {
        await using var c = await ContexteGuichet.CreerAsync(500_000m);
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.Guichet.PostAsync("api/guichet/operations", UsineApi.Xml(
            $"<OperationGuichet><Cle>{Guid.NewGuid()}</Cle><NumeroCompte>{c.Compte.NumeroCompte}</NumeroCompte>"
            + "<Sens>Retrait</Sens><Montant>100000</Montant>"
            + "<Piece><Type>CarteIdentite</Type><Numero>AB123456</Numero></Piece></OperationGuichet>"));

        await AssertRefusAsync(reponse, "PieceNonConforme");
    }

    [Fact]
    public async Task Un_client_sans_piece_enregistree_donne_le_meme_refus()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.OuvrirEtVerifierAsync();
        var sansPiece = await c.Usine.AjouterCompteAsync("Koffi", "Zinsou", 500_000m);

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Retrait", 100_000m, piece: "AB123456", numeroCompte: sansPiece.NumeroCompte);

        var (_, code, detail) = await OutilsGuichet.RefusAsync(reponse);
        Assert.Equal("PieceNonConforme", code);
        Assert.Contains("non conforme ou non enregistrée", detail);
    }

    [Fact]
    public async Task Pour_un_depot_la_piece_est_ignoree()
    {
        await using var c = await ContexteGuichet.CreerAsync(100_000m);
        await c.OuvrirEtVerifierAsync();

        var reponse = await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m, piece: "NIMPORTE-QUOI");

        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        Assert.Equal(110_000m, await c.SoldeAsync());
    }

    // ---------- Comptes ----------

    [Fact]
    public async Task La_recherche_trouve_par_nom_sans_accent_ni_casse_et_par_numero()
    {
        await using var c = await ContexteGuichet.CreerAsync(750_000m);
        var autre = await c.Usine.AjouterCompteAsync("Koffi", "Zinsou", 0m);

        foreach (var q in new[] { "elodie", "ÉLODIE", "dossou", "elodie dos", c.Compte.NumeroCompte, c.Compte.NumeroCompte.ToLowerInvariant() })
        {
            var xml = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync($"api/guichet/comptes?q={Uri.EscapeDataString(q)}"));
            Assert.Equal("ComptesGuichet", xml.Name.LocalName);
            var compte = Assert.Single(xml.Elements());
            Assert.Equal(c.Compte.NumeroCompte, UsineApi.Valeur(compte, "NumeroCompte"));
            Assert.Equal("Élodie Dossou", UsineApi.Valeur(compte, "Titulaire"));
            Assert.Equal("Courant", UsineApi.Valeur(compte, "Type"));
            Assert.Equal("750000", UsineApi.Valeur(compte, "Solde"));
            Assert.Equal("false", UsineApi.Valeur(compte, "Bloque"));
            Assert.Equal("Passeport", UsineApi.Valeur(compte, "TypePiece"));
            Assert.Equal("3456", UsineApi.Valeur(compte, "PieceFin"));
            Assert.DoesNotContain("mpreinte", compte.ToString());
        }

        var sansCritere = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/comptes"));
        Assert.Equal(2, sansCritere.Elements().Count());
        var seul = (await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/comptes?q=zinsou"))).Elements().Single();
        Assert.Equal(autre.NumeroCompte, UsineApi.Valeur(seul, "NumeroCompte"));
        Assert.Null(seul.Element("TypePiece"));
        Assert.Null(seul.Element("PieceFin"));
    }

    [Fact]
    public async Task La_recherche_est_limitee_a_50_comptes_tries_par_numero()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        for (var i = 0; i < 55; i++) await c.Usine.AjouterCompteAsync("Client", $"Numero{i}", 0m);

        var xml = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/comptes"));

        var numeros = xml.Elements().Select(e => UsineApi.Valeur(e, "NumeroCompte")!).ToList();
        Assert.Equal(50, numeros.Count);
        Assert.Equal(numeros.OrderBy(n => n, StringComparer.Ordinal), numeros);
    }

    [Fact]
    public async Task Le_titulaire_d_un_client_professionnel_est_sa_raison_sociale()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        var societe = await c.Usine.AjouterCompteAsync("X", "Société Atlantique SARL", 0m);
        await c.Usine.BaseAsync(async db =>
        {
            var client = await db.Clients.SingleAsync(x => x.Id == societe.ClientId);
            client.Type = TypeClient.Professionnel;
            return await db.SaveChangesAsync();
        });

        var xml = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync($"api/guichet/comptes/{societe.NumeroCompte}"));

        Assert.Equal("Compte", xml.Name.LocalName);
        Assert.Equal("Société Atlantique SARL", UsineApi.Valeur(xml, "Titulaire"));
        var parRecherche = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync("api/guichet/comptes?q=atlantique"));
        Assert.Single(parRecherche.Elements());
    }

    [Fact]
    public async Task Un_compte_inconnu_est_introuvable_a_la_consultation()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        var reponse = await c.Guichet.GetAsync("api/guichet/comptes/SB00000000000000");

        Assert.Equal(HttpStatusCode.NotFound, reponse.StatusCode);
    }

    // ---------- Droits ----------

    [Fact]
    public async Task Le_comptable_n_a_pas_acces_au_guichet()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await c.Comptable.GetAsync("api/guichet/caisse")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Comptable.GetAsync("api/guichet/comptes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await c.OperationAsync(Guid.NewGuid(), "Depot", 10_000m, client: c.Comptable)).StatusCode);
    }

    [Fact]
    public async Task Le_guichet_exige_une_authentification()
    {
        await using var c = await ContexteGuichet.CreerAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await c.Usine.ClientXml().GetAsync("api/guichet/caisse")).StatusCode);
    }
}
