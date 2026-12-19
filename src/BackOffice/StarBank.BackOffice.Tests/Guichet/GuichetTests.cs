using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Guichet;

public class GuichetTests
{
    private static string Url(string compte = "CPT-0091", string sens = "depot") => $"/Guichet/Operation?sens={sens}&compte={compte}";

    private static (string, string)[] Saisie(string montant, string compte = "CPT-0091", string piece = "BJ4521") =>
        [("Montant", montant), ("Piece", "cni"), ("NumeroPiece", piece), ("Motif", "Versement d'espèces au guichet de l'agence")];

    [Fact]
    public async Task Regles_et_liens()
    {
        Assert.Equal(1_000_000m, ReglesGuichet.SeuilValidation);
        Assert.Equal(SensGuichet.Retrait, LiensGuichet.LireSens("retrait"));
        Assert.Null(LiensGuichet.LireSens("autre"));
        Assert.Equal("/Guichet/Operation?sens=retrait&compte=CPT-0091", LiensGuichet.NouvelleOperation(SensGuichet.Retrait, "CPT-0091"));
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("/Guichet/Caisse")]
    [InlineData("/Guichet/Comptes")]
    [InlineData("/Guichet/Journal")]
    [InlineData("/Guichet/Operation?sens=depot")]
    public async Task Pages_affichees_sans_style_en_ligne(string url)
    {
        await using var usine = new UsineBackOffice();
        var reponse = await usine.Client(RolesApi.Guichetier).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.DoesNotContain(" style=\"", await reponse.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Comptable)]
    public async Task Autres_roles_sans_acces(string role)
    {
        await using var usine = new UsineBackOffice();
        var reponse = await usine.Client(role).GetAsync("/Guichet/Caisse");
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/AccesRefuse", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Panne_de_l_api_affiche_un_bandeau()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var reponse = await usine.Client(RolesApi.Guichetier).GetAsync("/Guichet/Caisse");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("Référence", await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sens_inconnu_donne_400_et_compte_inconnu_404()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/Guichet/Operation?sens=autre")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url("CPT-9999"))).StatusCode);
    }

    [Fact]
    public async Task Post_sans_jeton_antiforgery_refuse()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var reponse = await client.PostAsync(Url() + "&handler=Verifier", new FormUrlEncodedContent(new Dictionary<string, string> { ["Montant"] = "5000" }));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Montant_invalide_est_refuse_sans_fenetre_de_verification()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, Url());
        var reponse = await client.PostAsync(Url() + "&handler=Verifier", Formulaires.Champs(jeton, Saisie("10")));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.DoesNotContain("name=\"Cle\"", await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Depot_valide_ouvre_la_verification_puis_confirmation_redirige()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, Url());
        var verif = await client.PostAsync(Url() + "&handler=Verifier", Formulaires.Champs(jeton, Saisie("150000")));
        var html = await verif.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, verif.StatusCode);
        var m = System.Text.RegularExpressions.Regex.Match(html, "name=\"Cle\" value=\"([0-9a-f-]+)\"");
        Assert.True(m.Success);

        var champs = Saisie("150000").Append(("Cle", m.Groups[1].Value));
        // Sans la case de confirmation : la fenêtre reste ouverte.
        var sans = await client.PostAsync(Url() + "&handler=Confirmer", Formulaires.Champs(jeton, champs.ToArray()));
        Assert.Equal(HttpStatusCode.OK, sans.StatusCode);

        var avec = await client.PostAsync(Url() + "&handler=Confirmer", Formulaires.Champs(jeton, champs.Append(("Confirme", "true")).ToArray()));
        Assert.Equal(HttpStatusCode.Redirect, avec.StatusCode);
    }

    [Fact]
    public async Task Un_depot_initial_attendu_est_annonce_et_le_montant_propose_au_depot_seulement()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);

        var depot = await (await client.GetAsync(Url("CPT-0150"))).Content.ReadAsStringAsync();
        Assert.Contains("Dépôt initial attendu", depot);
        Assert.Contains("150", depot);
        Assert.Matches("name=\"Montant\"[^>]*value=\"150000\"|value=\"150000\"[^>]*name=\"Montant\"", depot);

        var retrait = await (await client.GetAsync(Url("CPT-0150", "retrait"))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Dépôt initial attendu", retrait);

        var autre = await (await client.GetAsync(Url("CPT-0091"))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Dépôt initial attendu", autre);
    }

    [Fact]
    public async Task Le_depot_ordinaire_efface_le_depot_initial_attendu()
    {
        var api = new FakeGuichetApi(Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions()), TimeProvider.System);
        var g = new Guichetier(AuthentificationTest.EmployeId, "guichet.01");
        Assert.Equal(150_000m, (await api.LireCompteAsync(g, "CPT-0150", CancellationToken.None))!.DepotInitialAttendu);

        await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0150", SensGuichet.Depot, 150_000m, null, null), CancellationToken.None);

        Assert.Null((await api.LireCompteAsync(g, "CPT-0150", CancellationToken.None))!.DepotInitialAttendu);
    }

    [Fact]
    public async Task Au_dela_du_seuil_l_operation_part_en_attente()
    {
        await using var usine = new UsineBackOffice();
        var api = new FakeGuichetApi(Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions()), TimeProvider.System);
        var g = new Guichetier(AuthentificationTest.EmployeId, "guichet.01");
        var r = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0091", SensGuichet.Depot, 1_500_000m, "Dépôt exceptionnel de la société", new(TypePiece.CarteIdentite, "BJ4521")), CancellationToken.None);
        Assert.Equal(IssueOperation.EnAttente, r.Issue);
        var e = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0091", SensGuichet.Depot, 1_000_000m, null, new(TypePiece.CarteIdentite, "BJ4521")), CancellationToken.None);
        Assert.Equal(IssueOperation.Executee, e.Issue);
    }

    [Fact]
    public async Task Les_retraits_en_attente_reduisent_le_solde_disponible()
    {
        var api = new FakeGuichetApi(Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions()), TimeProvider.System);
        var g = new Guichetier(AuthentificationTest.EmployeId, "guichet.01");
        const string motif = "Achat d'un véhicule, facture pro forma présentée par le client.";
        // CPT-0127 : 4 300 000 F. Deux retraits de 2 500 000 F en attente dépasseraient le solde.
        var a = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0127", SensGuichet.Retrait, 2_500_000m, motif, new(TypePiece.Passeport, "PA6129")), CancellationToken.None);
        Assert.Equal(IssueOperation.EnAttente, a.Issue);
        var b = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0127", SensGuichet.Retrait, 2_500_000m, motif, new(TypePiece.Passeport, "PA6129")), CancellationToken.None);
        Assert.Equal(IssueOperation.Refusee, b.Issue);
        Assert.Contains("disponible", b.Refus);
    }

    [Fact]
    public async Task Meme_cle_ne_cree_pas_deux_operations()
    {
        var api = new FakeGuichetApi(Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions()), TimeProvider.System);
        var g = new Guichetier(AuthentificationTest.EmployeId, "guichet.01");
        var d = new DemandeOperation(Guid.NewGuid(), "CPT-0102", SensGuichet.Depot, 5_000m, null, new(TypePiece.CarteIdentite, "BJ1188"));
        var a = await api.EnregistrerAsync(g, d, CancellationToken.None);
        var b = await api.EnregistrerAsync(g, d, CancellationToken.None);
        Assert.Equal(a.Reference, b.Reference);
    }

    // ---------- Caisse : ouverture et clôture ----------

    private static FakeGuichetApi Fausse(string? etat = null) => new(
        Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions { EtatClients = etat }), TimeProvider.System);

    private static readonly Guichetier GuichetierUn = new(AuthentificationTest.EmployeId, "guichet.01");

    private static DemandeOperation Depot5000(Guid? cle = null) =>
        new(cle ?? Guid.NewGuid(), "CPT-0102", SensGuichet.Depot, 5_000m, null, null);

    [Fact]
    public async Task Fake_la_caisse_de_demonstration_est_ouverte_et_les_autres_doivent_l_ouvrir()
    {
        var c = await Fausse().LireCaisseAsync(GuichetierUn, CancellationToken.None);
        Assert.Equal(StatutCaisse.Ouverte, c.Statut);
        Assert.Equal(FakeGuichetApi.FondsOuvertureDemo, c.FondsOuverture);
        Assert.NotNull(c.OuverteLe);
        Assert.Equal(8, c.Operations.Count);

        var autre = await Fausse().LireCaisseAsync(new Guichetier(Guid.NewGuid(), "guichet.02"), CancellationToken.None);
        Assert.Equal(StatutCaisse.NonOuverte, autre.Statut);
        Assert.Equal(0m, autre.FondsOuverture);

        var vide = await Fausse("vide").LireCaisseAsync(GuichetierUn, CancellationToken.None);
        Assert.Equal(StatutCaisse.NonOuverte, vide.Statut);
        Assert.Empty(vide.Operations);
    }

    [Fact]
    public async Task Fake_aucune_operation_sans_caisse_ouverte_puis_ouverture_et_operation()
    {
        var api = Fausse("vide");
        var avant = await api.EnregistrerAsync(GuichetierUn, Depot5000(), CancellationToken.None);
        Assert.Equal(IssueOperation.CaisseFermee, avant.Issue);
        Assert.NotNull(avant.Refus);

        var ouverture = await api.OuvrirCaisseAsync(GuichetierUn, 2_000_000m, CancellationToken.None);
        Assert.False(ouverture.Refusee);
        Assert.Equal(StatutCaisse.Ouverte, ouverture.Caisse!.Statut);
        Assert.Equal(2_000_000m, ouverture.Caisse.FondsOuverture);

        var apres = await api.EnregistrerAsync(GuichetierUn, Depot5000(), CancellationToken.None);
        Assert.Equal(IssueOperation.Executee, apres.Issue);
        Assert.Single((await api.LireCaisseAsync(GuichetierUn, CancellationToken.None)).Operations);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100_000_001)]
    public async Task Fake_fonds_hors_limites_refuse(long fonds)
    {
        var r = await Fausse("vide").OuvrirCaisseAsync(GuichetierUn, fonds, CancellationToken.None);
        Assert.True(r.Refusee);
        Assert.Contains("fonds", r.Refus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Fake_fonds_a_zero_et_au_maximum_acceptes_mais_pas_de_deuxieme_ouverture()
    {
        Assert.False((await Fausse("vide").OuvrirCaisseAsync(GuichetierUn, 0m, CancellationToken.None)).Refusee);
        var api = Fausse("vide");
        Assert.False((await api.OuvrirCaisseAsync(GuichetierUn, ReglesGuichet.FondsMaximum, CancellationToken.None)).Refusee);
        var deuxieme = await api.OuvrirCaisseAsync(GuichetierUn, 1_000m, CancellationToken.None);
        Assert.True(deuxieme.Refusee);
        Assert.Contains("déjà", deuxieme.Refus);
    }

    [Fact]
    public async Task Fake_cloture_enregistre_les_especes_puis_ferme_la_caisse_sans_reouverture()
    {
        var api = Fausse();
        var r = await api.CloturerCaisseAsync(GuichetierUn, 4_800_000m, CancellationToken.None);
        Assert.False(r.Refusee);
        Assert.Equal(StatutCaisse.Cloturee, r.Caisse!.Statut);
        Assert.Equal(4_800_000m, r.Caisse.EspecesComptees);
        Assert.NotNull(r.Caisse.ClotureeLe);

        Assert.Equal(IssueOperation.CaisseFermee, (await api.EnregistrerAsync(GuichetierUn, Depot5000(), CancellationToken.None)).Issue);
        Assert.True((await api.CloturerCaisseAsync(GuichetierUn, 1m, CancellationToken.None)).Refusee);
        Assert.True((await api.OuvrirCaisseAsync(GuichetierUn, 1m, CancellationToken.None)).Refusee);
    }

    [Fact]
    public async Task Fake_cloture_sans_caisse_ouverte_ou_negative_refusee()
    {
        Assert.True((await Fausse("vide").CloturerCaisseAsync(GuichetierUn, 0m, CancellationToken.None)).Refusee);
        Assert.True((await Fausse().CloturerCaisseAsync(GuichetierUn, -1m, CancellationToken.None)).Refusee);
        Assert.False((await Fausse().CloturerCaisseAsync(GuichetierUn, 0m, CancellationToken.None)).Refusee);
    }

    [Fact]
    public async Task Fake_retrait_sans_piece_enregistree_refuse_mais_depot_accepte_sans_piece()
    {
        var api = Fausse();
        // CPT-0059 : aucune pièce enregistrée.
        var retrait = await api.EnregistrerAsync(GuichetierUn, new DemandeOperation(Guid.NewGuid(), "CPT-0059", SensGuichet.Retrait, 10_000m, null,
            new PiecePresentee(TypePiece.CarteIdentite, "BJ3357")), CancellationToken.None);
        Assert.Equal(IssueOperation.Refusee, retrait.Issue);
        Assert.Contains("non enregistrée", retrait.Refus);
        var depot = await api.EnregistrerAsync(GuichetierUn, new DemandeOperation(Guid.NewGuid(), "CPT-0059", SensGuichet.Depot, 10_000m, null, null), CancellationToken.None);
        Assert.Equal(IssueOperation.Executee, depot.Issue);
        Assert.Null((await api.LireCompteAsync(GuichetierUn, "CPT-0059", CancellationToken.None))!.Piece);
    }

    [Fact]
    public async Task Fake_retrait_avec_une_mauvaise_piece_refuse_et_la_bonne_passe()
    {
        var api = Fausse();
        DemandeOperation Retrait(PiecePresentee p) => new(Guid.NewGuid(), "CPT-0097", SensGuichet.Retrait, 10_000m, null, p);
        Assert.Equal(IssueOperation.Refusee, (await api.EnregistrerAsync(GuichetierUn, Retrait(new(TypePiece.CarteIdentite, "BJ2046")), CancellationToken.None)).Issue);
        Assert.Equal(IssueOperation.Refusee, (await api.EnregistrerAsync(GuichetierUn, Retrait(new(TypePiece.Passeport, "PA9999")), CancellationToken.None)).Issue);
        Assert.Equal(IssueOperation.Executee, (await api.EnregistrerAsync(GuichetierUn, Retrait(new(TypePiece.Passeport, "PA2046")), CancellationToken.None)).Issue);
    }

    [Fact]
    public async Task Fake_cle_d_un_autre_employe_refusee_et_un_refus_est_rejouable()
    {
        var api = Fausse();
        var autre = new Guichetier(Guid.NewGuid(), "guichet.02");
        await api.OuvrirCaisseAsync(autre, 100_000m, CancellationToken.None);
        var cle = Guid.NewGuid();
        Assert.Equal(IssueOperation.Executee, (await api.EnregistrerAsync(GuichetierUn, Depot5000(cle), CancellationToken.None)).Issue);
        var vol = await api.EnregistrerAsync(autre, Depot5000(cle), CancellationToken.None);
        Assert.Equal(IssueOperation.Refusee, vol.Issue);

        // Un refus n'est pas mémorisé : la même clé peut resservir une fois la cause levée.
        var cle2 = Guid.NewGuid();
        var petit = new DemandeOperation(cle2, "CPT-0102", SensGuichet.Depot, 10m, null, null);
        Assert.Equal(IssueOperation.Refusee, (await api.EnregistrerAsync(GuichetierUn, petit, CancellationToken.None)).Issue);
        Assert.Equal(IssueOperation.Executee, (await api.EnregistrerAsync(GuichetierUn, petit with { Montant = 5_000m }, CancellationToken.None)).Issue);
    }

    // ---------- Pages Caisse et Opération ----------

    [Fact]
    public async Task Page_caisse_non_ouverte_propose_l_ouverture_puis_la_cloture()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["ApiCore:Demo:EtatClients"] = "vide";
        var client = usine.Client(RolesApi.Guichetier);

        var html = await (await client.GetAsync("/Guichet/Caisse")).Content.ReadAsStringAsync();
        Assert.Contains("Ouvrir la caisse", html);
        Assert.DoesNotContain("Clôturer la caisse", html);

        var jeton = await Formulaires.JetonAsync(client, "/Guichet/Caisse");
        var ouverture = await client.PostAsync("/Guichet/Caisse?handler=Ouvrir", Formulaires.Champs(jeton, ("FondsOuverture", "5 000 000")));
        Assert.Equal(HttpStatusCode.Redirect, ouverture.StatusCode);
        Assert.Equal("/Guichet/Caisse", ouverture.Headers.Location!.OriginalString);

        html = await (await client.GetAsync("/Guichet/Caisse")).Content.ReadAsStringAsync();
        Assert.Contains("Clôturer la caisse", html);
        Assert.DoesNotContain("t-ouvrir", html);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("100000001")]
    public async Task Ouverture_avec_un_fonds_invalide_reste_sur_la_page_avec_l_erreur(string fonds)
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["ApiCore:Demo:EtatClients"] = "vide";
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, "/Guichet/Caisse");

        var reponse = await client.PostAsync("/Guichet/Caisse?handler=Ouvrir", Formulaires.Champs(jeton, ("FondsOuverture", fonds)));

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("champ-aide--err", await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ouverture_et_cloture_sans_jeton_antiforgery_refusees()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        foreach (var handler in new[] { "Ouvrir", "Cloturer" })
        {
            var reponse = await client.PostAsync($"/Guichet/Caisse?handler={handler}", new FormUrlEncodedContent(new Dictionary<string, string> { ["FondsOuverture"] = "1000", ["EspecesComptees"] = "1000" }));
            Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        }
    }

    [Fact]
    public async Task Cloture_affiche_le_recapitulatif_avec_l_ecart()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var html = await (await client.GetAsync("/Guichet/Caisse")).Content.ReadAsStringAsync();
        Assert.Contains("Clôturer la caisse", html);
        Assert.Contains("Espèces attendues en caisse", html);

        var jeton = await Formulaires.JetonAsync(client, "/Guichet/Caisse");
        var cloture = await client.PostAsync("/Guichet/Caisse?handler=Cloturer", Formulaires.Champs(jeton, ("EspecesComptees", "5000000")));
        Assert.Equal(HttpStatusCode.Redirect, cloture.StatusCode);

        html = await (await client.GetAsync("/Guichet/Caisse")).Content.ReadAsStringAsync();
        Assert.Contains("Caisse clôturée à", html);
        Assert.Contains("Manquant de", html);
        Assert.DoesNotContain("t-cloturer", html);
        Assert.DoesNotContain("t-ouvrir", html);
    }

    [Fact]
    public async Task Cloture_avec_un_montant_illisible_reste_sur_la_page()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, "/Guichet/Caisse");
        var reponse = await client.PostAsync("/Guichet/Caisse?handler=Cloturer", Formulaires.Champs(jeton, ("EspecesComptees", "12,5")));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("champ-aide--err", await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Page_operation_caisse_non_ouverte_renvoie_vers_la_caisse()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["ApiCore:Demo:EtatClients"] = "vide";
        var reponse = await usine.Client(RolesApi.Guichetier).GetAsync(Url());
        var html = await reponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("La caisse n&#x27;est pas ouverte", html);
        Assert.Contains("href=\"/Guichet/Caisse\"", html);
        Assert.DoesNotContain("Continuer vers la vérification", html);
    }

    [Fact]
    public async Task Verifier_avec_la_caisse_fermee_n_ouvre_pas_la_fenetre()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["ApiCore:Demo:EtatClients"] = "vide";
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, Url());
        var reponse = await client.PostAsync(Url() + "&handler=Verifier", Formulaires.Champs(jeton, Saisie("150000")));
        var html = await reponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("Caisse fermée", html);
        Assert.DoesNotContain("name=\"Cle\"", html);
    }

    [Fact]
    public async Task Confirmer_quand_l_api_repond_caisse_fermee_affiche_le_message_et_le_lien()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, Url());
        var verif = await client.PostAsync(Url() + "&handler=Verifier", Formulaires.Champs(jeton, Saisie("150000")));
        var cle = System.Text.RegularExpressions.Regex.Match(await verif.Content.ReadAsStringAsync(), "name=\"Cle\" value=\"([0-9a-f-]+)\"").Groups[1].Value;

        // La caisse est clôturée entre la vérification et la confirmation.
        await client.PostAsync("/Guichet/Caisse?handler=Cloturer", Formulaires.Champs(jeton, ("EspecesComptees", "5000000")));

        var champs = Saisie("150000").Append(("Cle", cle)).Append(("Confirme", "true")).ToArray();
        var reponse = await client.PostAsync(Url() + "&handler=Confirmer", Formulaires.Champs(jeton, champs));
        var html = await reponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("Caisse fermée", html);
        Assert.Contains("href=\"/Guichet/Caisse\"", html);
    }

    [Fact]
    public async Task Retrait_sur_un_compte_sans_piece_enregistree_est_refuse_a_la_saisie()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var url = Url("CPT-0059", "retrait");
        var jeton = await Formulaires.JetonAsync(client, url);
        var reponse = await client.PostAsync(url + "&handler=Verifier", Formulaires.Champs(jeton, Saisie("10000")));
        var html = await reponse.Content.ReadAsStringAsync();
        Assert.Contains("Aucune pièce n&#x27;est enregistrée", html);
        Assert.DoesNotContain("name=\"Cle\"", html);
    }

    [Fact]
    public void Types_de_piece_et_regles_alignes_sur_la_liste_commune()
    {
        Assert.Equal(["CarteIdentite", "Passeport", "Cip", "CarteSejour", "CarteConsulaire"], Enum.GetNames<TypePiece>());
        Assert.Equal(["CarteIdentite", "Passeport", "Cip", "CarteSejour", "CarteConsulaire"], Enum.GetNames<StarBank.BackOffice.Conseil.ApiCore.PieceIdentite>());
        Assert.Equal(100_000_000m, ReglesGuichet.FondsMaximum);
        Assert.All(Enum.GetValues<TypePiece>(), t => Assert.NotNull(StarBank.BackOffice.Guichet.Operations.VueOperation.CodePiece(t)));
    }
}
