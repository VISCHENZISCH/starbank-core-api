using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Comptabilite.ApiCore;
using StarBank.BackOffice.Comptabilite.Transactions;
using StarBank.BackOffice.Tests.Cache;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Comptabilite;

/// <summary>Mise en forme et lecture des paramètres, sans hôte.</summary>
public class TransactionsEnAttenteVueTests
{
    private static readonly Validateur Comptable = new(AuthentificationTest.EmployeId, "compta.01");

    private static FakeTransactionsEnAttenteApi Api(string? etat = null) =>
        new(Options.Create(new DemoOptions { EtatClients = etat }), TimeProvider.System);

    [Theory]
    [InlineData("valider", DecisionTransaction.Valider)]
    [InlineData("rejeter", DecisionTransaction.Rejeter)]
    [InlineData(null, null)]
    [InlineData("REJETER", null)]
    [InlineData("annuler", null)]
    public void Decision_lue_strictement(string? code, DecisionTransaction? attendu) =>
        Assert.Equal(attendu, VueTransactionsEnAttente.LireDecision(code));

    [Fact]
    public async Task Les_quatre_transactions_de_demonstration_les_plus_anciennes_d_abord()
    {
        var liste = await Api().ListerAsync(Comptable, CancellationToken.None);
        Assert.Equal(["TRX-88190", "TRX-88199", "TRX-88213", "TRX-88207"], liste.Select(t => t.Reference));

        var ligne = VueTransactionsEnAttente.Ligne(liste.Single(t => t.Reference == "TRX-88213"));
        Assert.Equal("CPT-0074", ligne.Compte);
        Assert.Equal("3\u00A0480\u00A0000 F", ligne.Montant);
        Assert.Equal("Saisie par conseiller.02 · 11:15", ligne.Saisie);
        Assert.Equal($"/Comptabilite/TransactionsEnAttente?transaction={ligne.Id}&decision=rejeter", ligne.UrlRejeter);
        Assert.Equal("Validation · 4 en attente", VueTransactionsEnAttente.SurTitre(liste.Count));
    }

    [Theory]
    [InlineData("CPT-0203", "Rosine Agbo", "Vers CPT-0203 · Rosine Agbo")]
    [InlineData("CPT-0203", null, "Vers CPT-0203")]
    [InlineData(null, null, null)]
    public void Le_beneficiaire_d_un_virement_est_affiche(string? compte, string? titulaire, string? attendu)
    {
        var t = new TransactionEnAttente(Guid.NewGuid(), "TRX-1", "CPT-1", "Client", "Virement", 1_000m, "conseiller.02",
            DateTimeOffset.UnixEpoch, compte, titulaire);
        Assert.Equal(attendu, VueTransactionsEnAttente.Ligne(t).Beneficiaire);
    }

    [Fact]
    public void Libelles_de_la_fenetre_selon_la_decision()
    {
        var ligne = new LigneTransactionVue(Guid.NewGuid(), "TRX-1", "CPT-1", "Client", "Op", "1 F", "Saisie", "/v", "/r");
        var rejet = VueTransactionsEnAttente.Fenetre(ligne, DecisionTransaction.Rejeter);
        Assert.Equal("Rejeter la transaction", rejet.Titre);
        Assert.Equal("Rejeter définitivement", rejet.Bouton);
        Assert.Equal("J'ai prévenu le client, ou il le sera par son conseiller", rejet.Confirmation);
        var validation = VueTransactionsEnAttente.Fenetre(ligne, DecisionTransaction.Valider);
        Assert.Equal("Valider la transaction", validation.Bouton);
        Assert.Equal("J'ai vérifié les pièces justificatives", validation.Confirmation);
        Assert.Equal("TRX-88213 rejetée · motif enregistré dans le journal d'audit", VueTransactionsEnAttente.Toast("TRX-88213", DecisionTransaction.Rejeter));
        Assert.Equal("Mot de passe incorrect. 2 essais restants avant le verrouillage du poste.", VueTransactionsEnAttente.EssaisRestants(2));
        Assert.Equal("Mot de passe incorrect. 1 essai restant avant le verrouillage du poste.", VueTransactionsEnAttente.EssaisRestants(1));
    }

    [Fact]
    public async Task Quatre_yeux_l_auteur_ne_decide_pas_de_sa_propre_saisie()
    {
        var api = Api();
        var issue = await api.DeciderAsync(new Validateur(Guid.NewGuid(), "conseiller.02"), FakeTransactionsEnAttenteApi.IdDe(88213),
            DecisionTransaction.Valider, "Pièces vérifiées et conformes au dossier.", CancellationToken.None);
        Assert.Equal(IssueDecision.QuatreYeux, issue);
        Assert.Equal(4, (await api.ListerAsync(Comptable, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Une_seule_decision_par_transaction()
    {
        var api = Api();
        var id = FakeTransactionsEnAttenteApi.IdDe(88199);
        Assert.Equal(IssueDecision.Faite, await api.DeciderAsync(Comptable, id, DecisionTransaction.Valider, "Pièces vérifiées et conformes.", CancellationToken.None));
        Assert.Equal(IssueDecision.DejaTraitee, await api.DeciderAsync(Comptable, id, DecisionTransaction.Rejeter, "Pièces vérifiées et conformes.", CancellationToken.None));
        Assert.Equal(IssueDecision.Introuvable, await api.DeciderAsync(Comptable, Guid.NewGuid(), DecisionTransaction.Rejeter, "Pièces vérifiées et conformes.", CancellationToken.None));
        Assert.DoesNotContain(await api.ListerAsync(Comptable, CancellationToken.None), t => t.Id == id);
    }

    [Fact]
    public async Task Panne_simulee()
    {
        await Assert.ThrowsAsync<ApiCoreException>(() => Api("erreur").ListerAsync(Comptable, CancellationToken.None));
    }

    [Fact]
    public async Task Essais_comptes_par_employe_et_effaces_apres_une_reussite()
    {
        var essais = new EssaisMotDePasse(OutilsCache.EnMemoire());
        var a = Guid.NewGuid();
        Assert.Equal(2, await essais.EchecAsync(a));
        Assert.Equal(2, await essais.EchecAsync(Guid.NewGuid()));
        Assert.Equal(1, await essais.EchecAsync(a));
        await essais.ReussiteAsync(a);
        Assert.Equal(2, await essais.EchecAsync(a));
        Assert.Equal(1, await essais.EchecAsync(a));
        Assert.Equal(0, await essais.EchecAsync(a));
    }
}

public class TransactionsEnAttenteIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Url = "/Comptabilite/TransactionsEnAttente";
    private const string Motif = "Chèque n°3 non signé, à représenter par le client.";
    private static readonly Guid Tossou = FakeTransactionsEnAttenteApi.IdDe(88190);
    private static readonly Guid Zinsou = FakeTransactionsEnAttenteApi.IdDe(88199);
    private static readonly Guid Houngbedji = FakeTransactionsEnAttenteApi.IdDe(88213);

    private static string Texte(string html) => WebUtility.HtmlDecode(html);

    private static string Fenetre(Guid id, string decision) => $"{Url}?transaction={id}&decision={decision}";

    private async Task<string> PageAsync(HttpClient client, string url)
    {
        var reponse = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        return Texte(await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Liste_de_demonstration_avec_la_pastille_du_menu()
    {
        var html = await PageAsync(usine.Client(RolesApi.Comptable), Url);
        Assert.Contains("<h1 class=\"sb-h1\">Transactions en attente</h1>", html);
        Assert.Contains("Établissements Commerciaux et Agricoles Houngbédji-Adjovi & Fils SARL (succursale de Porto-Novo)", html);
        Assert.Contains("Saisie par conseiller.02 · 11:15", html);
        Assert.Contains($"href=\"{Fenetre(Houngbedji, "rejeter")}\"", html.Replace("&amp;", "&"));
        Assert.Contains("aria-label=\"Valider TRX-88213\"", html);
        Assert.Matches(@"en attente</p>", html);
        Assert.DoesNotContain("role=\"dialog\"", html);
        Assert.DoesNotContain(" style=\"", html);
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
    public async Task Fenetre_rendue_par_le_serveur()
    {
        var client = usine.Client(RolesApi.Comptable);
        var html = await PageAsync(client, Fenetre(Houngbedji, "rejeter"));
        Assert.Contains("role=\"dialog\" aria-modal=\"true\"", html);
        Assert.Contains("Action sensible · irréversible", html);
        Assert.Contains("Rejeter définitivement", html);
        Assert.Contains("name=\"decision\" value=\"rejeter\"", html);
        Assert.Contains("type=\"password\"", html);
        Assert.Contains("autocomplete=\"current-password\"", html);
        Assert.Contains("Enregistré dans le journal d'audit avec <span class=\"mono\">compta.01</span>", html);

        Assert.Contains("J'ai vérifié les pièces justificatives", await PageAsync(client, Fenetre(Houngbedji, "valider")));
        Assert.DoesNotContain("role=\"dialog\"", await PageAsync(client, Fenetre(Houngbedji, "supprimer")));
        Assert.DoesNotContain("role=\"dialog\"", await PageAsync(client, Fenetre(Guid.NewGuid(), "rejeter")));
    }

    [Fact]
    public async Task La_decision_exige_le_jeton_antiforgery()
    {
        var reponse = await usine.Client(RolesApi.Comptable).PostAsync(Url + "?handler=Decider",
            new FormUrlEncodedContent([new("transaction", Houngbedji.ToString()), new("decision", "rejeter"),
                new("Motif", Motif), new("MotDePasse", UsineBackOffice.MotDePasseDemo), new("Confirme", "true")]));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Champs_manquants_la_fenetre_reste_ouverte()
    {
        var client = usine.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(client, Url);
        var reponse = await client.PostAsync(Url + "?handler=Decider",
            Formulaires.Champs(jeton, ("transaction", Houngbedji.ToString()), ("decision", "rejeter"), ("Motif", "trop court")));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("role=\"dialog\"", html);
        // L'aide du motif décrit la règle : elle passe en erreur au lieu d'un second message.
        Assert.Contains("class=\"champ-aide champ-aide--err\"", html);
        Assert.Contains("Saisissez votre mot de passe.", html);
        Assert.Contains("Cochez la case pour confirmer.", html);
        Assert.Matches(">\\s*trop court</textarea>", html);
    }

    [Fact]
    public async Task Decision_inconnue_refusee()
    {
        var client = usine.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(client, Url);
        var reponse = await client.PostAsync(Url + "?handler=Decider",
            Formulaires.Champs(jeton, ("transaction", Houngbedji.ToString()), ("decision", "annuler"), ("Motif", Motif),
                ("MotDePasse", UsineBackOffice.MotDePasseDemo), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Rejet_puis_notification_et_transaction_retiree()
    {
        var client = usine.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(client, Url);
        var reponse = await client.PostAsync(Url + "?handler=Decider",
            Formulaires.Champs(jeton, ("transaction", Tossou.ToString()), ("decision", "rejeter"), ("Motif", Motif),
                ("MotDePasse", UsineBackOffice.MotDePasseDemo), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal(Url, reponse.Headers.Location!.OriginalString);

        var html = await PageAsync(client, Url);
        Assert.Contains("TRX-88190 rejetée · motif enregistré dans le journal d'audit", html);
        Assert.DoesNotContain("Mireille Tossou", html);

        // Deuxième envoi (double clic, autre onglet) : rien ne change.
        var encore = await client.PostAsync(Url + "?handler=Decider",
            Formulaires.Champs(jeton, ("transaction", Tossou.ToString()), ("decision", "valider"), ("Motif", Motif),
                ("MotDePasse", UsineBackOffice.MotDePasseDemo), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, encore.StatusCode);
        Assert.Contains("Aucun changement : la transaction a déjà été traitée.", await PageAsync(client, Url));
    }

    [Fact]
    public async Task Mot_de_passe_incorrect_le_mot_de_passe_n_est_pas_renvoye()
    {
        var client = usine.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(client, Url);
        var reponse = await client.PostAsync(Url + "?handler=Decider",
            Formulaires.Champs(jeton, ("transaction", Zinsou.ToString()), ("decision", "valider"), ("Motif", Motif),
                ("MotDePasse", "pas-le-bon-mot-de-passe"), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("essais restants avant le verrouillage du poste.", html);
        Assert.DoesNotContain("pas-le-bon-mot-de-passe", html);
        Assert.Contains(Motif, html);
        Assert.Contains("Ghislain Zinsou", html);

        // Une saisie juste efface le compteur.
        var ok = await client.PostAsync(Url + "?handler=Decider",
            Formulaires.Champs(jeton, ("transaction", Zinsou.ToString()), ("decision", "valider"), ("Motif", Motif),
                ("MotDePasse", UsineBackOffice.MotDePasseDemo), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Contains("TRX-88199 validée", await PageAsync(client, Url));
    }

    [Fact]
    public async Task Trois_mots_de_passe_incorrects_verrouillent_le_poste()
    {
        using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(client, Url);
        HttpResponseMessage reponse = null!;
        for (var i = 0; i < EssaisMotDePasse.Maximum; i++)
            reponse = await client.PostAsync(Url + "?handler=Decider",
                Formulaires.Champs(jeton, ("transaction", Houngbedji.ToString()), ("decision", "rejeter"), ("Motif", Motif),
                    ("MotDePasse", "faux-" + i), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/Connexion", reponse.Headers.Location!.OriginalString);
        Assert.Contains(reponse.Headers.GetValues("Set-Cookie"), c => c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
        // Rien n'a été décidé.
        Assert.Contains("TRX-88213", await PageAsync(u.Client(RolesApi.Comptable), Url));
    }

    /// <summary>Les données de démonstration, sauf que l'API Core refuse toute décision pour une règle de gestion (422 sans code connu).</summary>
    private sealed class ApiQuiRefuse(FakeTransactionsEnAttenteApi demo, string detail) : ITransactionsEnAttenteApi
    {
        public Task<IReadOnlyList<TransactionEnAttente>> ListerAsync(Validateur comptable, CancellationToken ct) => demo.ListerAsync(comptable, ct);
        public Task<IssueDecision> DeciderAsync(Validateur comptable, Guid transactionId, DecisionTransaction decision, string motif, CancellationToken ct) =>
            throw new ApiCoreException(HttpStatusCode.UnprocessableEntity, "Refus", probleme: new ProblemeApi("Règle métier non respectée", detail,
                new Dictionary<string, string>()));
        public Task<PageHistorique> ListerHistoriqueAsync(Validateur comptable, RechercheHistorique recherche, CancellationToken ct) =>
            demo.ListerHistoriqueAsync(comptable, recherche, ct);
        public Task<DecisionPassee?> LireDecisionAsync(Validateur comptable, Guid transactionId, CancellationToken ct) =>
            demo.LireDecisionAsync(comptable, transactionId, ct);
        public Task<EtatDuJour> LireEtatDuJourAsync(Validateur comptable, DateOnly jour, CancellationToken ct) =>
            demo.LireEtatDuJourAsync(comptable, jour, ct);
    }

    [Fact]
    public async Task Refus_metier_de_l_api_son_message_s_affiche_et_la_fenetre_reste_ouverte()
    {
        using var u = new UsineBackOffice();
        var demo = new FakeTransactionsEnAttenteApi(Options.Create(new DemoOptions()), TimeProvider.System);
        u.Remplacements.Add(s => s.AddSingleton<ITransactionsEnAttenteApi>(new ApiQuiRefuse(demo, "Solde insuffisant sur le compte CPT-0074.")));
        var client = u.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(client, Url);

        var reponse = await client.PostAsync(Url + "?handler=Decider",
            Formulaires.Champs(jeton, ("transaction", Zinsou.ToString()), ("decision", "valider"), ("Motif", Motif),
                ("MotDePasse", UsineBackOffice.MotDePasseDemo), ("Confirme", "true")));

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("Solde insuffisant sur le compte CPT-0074. L'opération reste en attente : vérifiez-la ou rejetez-la.", html);
        Assert.DoesNotContain("le service ne répond pas", html);
        Assert.Contains("role=\"dialog\"", html);
        Assert.Contains("Ghislain Zinsou", html);
        Assert.DoesNotContain(UsineBackOffice.MotDePasseDemo, html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Le_beneficiaire_du_virement_est_visible_dans_la_liste_et_dans_la_fenetre()
    {
        using var u = new UsineBackOffice(); // base factice neuve : aucun autre test n'a encore traité ce virement
        var client = u.Client(RolesApi.Comptable);
        Assert.Contains("Vers CPT-0203 · Rosine Agbo", await PageAsync(client, Url));
        Assert.Contains("Vers CPT-0203 · Rosine Agbo", await PageAsync(client, Fenetre(Zinsou, "valider")));
    }

    [Fact]
    public async Task La_fenetre_montre_le_libelle_et_le_motif_de_saisie_qui_expliquent_l_attente()
    {
        using var u = new UsineBackOffice(); // base factice neuve : aucun autre test n'a encore traité ces opérations
        var client = u.Client(RolesApi.Comptable);

        var cumul = await PageAsync(client, Fenetre(Tossou, "valider"));
        Assert.Contains("Libellé : Retrait d'espèces · cumul du jour au-delà du seuil", cumul);

        var motif = await PageAsync(client, Fenetre(FakeTransactionsEnAttenteApi.IdDe(88213), "valider"));
        Assert.Contains("Motif de saisie : « Remise de fin de mois des recettes de la succursale, bordereau joint. »", motif);
        Assert.DoesNotContain("Motif de saisie", await PageAsync(client, Fenetre(Tossou, "valider")));
    }

    [Fact]
    public async Task Etat_vide()
    {
        using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Comptable);
        var jeton = await Formulaires.JetonAsync(client, Url);
        foreach (var n in new[] { 88190, 88199, 88207, 88213 })
            await client.PostAsync(Url + "?handler=Decider",
                Formulaires.Champs(jeton, ("transaction", FakeTransactionsEnAttenteApi.IdDe(n).ToString()), ("decision", "valider"),
                    ("Motif", Motif), ("MotDePasse", UsineBackOffice.MotDePasseDemo), ("Confirme", "true")));
        var html = await PageAsync(client, Url);
        Assert.Contains("Plus rien à valider", html);
        Assert.Contains("Validation · 0 en attente", html);
        Assert.DoesNotContain("<table", html);
    }

    [Fact]
    public async Task Panne_de_l_api_bandeau_d_erreur()
    {
        using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var html = await PageAsync(u.Client(RolesApi.Comptable), Url);
        Assert.Contains("Impossible de charger les transactions", html);
        Assert.Contains("Le service des transactions ne répond pas.", html);
    }
}
