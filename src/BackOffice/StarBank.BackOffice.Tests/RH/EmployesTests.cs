using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

using StarBank.BackOffice.RH.ApiCore;
using StarBank.BackOffice.RH.Employes;

namespace StarBank.BackOffice.Tests.RH;

public class EmployesVueTests
{
    [Fact]
    public void Matricule_doit_correspondre_au_role()
    {
        var v = VueNouvelEmploye.Valider(new SaisieEmploye("Aïcha Dossou", "GCH-010", "aicha.dossou", "conseil", Mode: "provisoire"), false, Guid.NewGuid(), "x");
        Assert.True(v.Erreurs.ContainsKey("Matricule"));
        var ok = VueNouvelEmploye.Valider(new SaisieEmploye("Aïcha Dossou", "cns-010", "aicha.dossou", "conseil", Mode: "provisoire"), false, Guid.NewGuid(), "x");
        Assert.NotNull(ok.Demande);
        Assert.Equal("CNS-010", ok.Demande!.Matricule);
    }

    [Fact]
    public void Seul_un_administrateur_attribue_le_role_administrateur()
    {
        Assert.Null(VueNouvelEmploye.LireRole("admin", false));
        Assert.Equal(RolesApi.Administrateur, VueNouvelEmploye.LireRole("admin", true));
    }

    [Fact]
    public void Mot_de_passe_provisoire_long_et_aleatoire()
    {
        var a = VueNouvelEmploye.MotDePasseProvisoire();
        Assert.True(a.Length >= 12);
        Assert.NotEqual(a, VueNouvelEmploye.MotDePasseProvisoire());
    }

    [Fact]
    public void Un_401_de_l_api_parle_de_session_et_non_de_refus()
    {
        Assert.Equal(VueEmployes.MessageSessionExpiree,
            VueEmployes.MessageErreurApi(new StarBank.BackOffice.Commun.ApiCore.ApiCoreException(HttpStatusCode.Unauthorized, "401")));
        Assert.Contains("refusé la demande (403)",
            VueEmployes.MessageErreurApi(new StarBank.BackOffice.Commun.ApiCore.ApiCoreException(HttpStatusCode.Forbidden, "403")));
        Assert.Contains("ne répond pas (503)",
            VueEmployes.MessageErreurApi(new StarBank.BackOffice.Commun.ApiCore.ApiCoreException(null, "panne")));
    }
}

public class EmployesIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private static string Fiche(int n) => $"/RH/Employes/{FakeEmployesApi.IdDe(n)}";
    private const string Motif = "Fin de contrat au 31 décembre, demande de la direction.";

    [Fact]
    public async Task Liste_des_employes()
    {
        var r = await usine.Client(RolesApi.RH).GetAsync("/RH/Employes");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("CNS-003", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.Comptable)]
    public async Task Acces_refuse_aux_autres_roles(string role)
    {
        Assert.Equal(HttpStatusCode.Redirect, (await usine.Client(role).GetAsync("/RH/Employes")).StatusCode);
    }

    private static UsineBackOffice AvecPostes()
    {
        var u = new UsineBackOffice();
        u.Configuration["BackOffice:Postes:Noms:0:Adresse"] = "10.10.30.21";
        u.Configuration["BackOffice:Postes:Noms:0:Nom"] = "Conseil 1";
        return u;
    }

    [Fact]
    public async Task Fiche_montre_la_derniere_adresse_ip_et_le_nom_du_poste()
    {
        await using var u = AvecPostes();
        // 1001 : dernière connexion depuis 10.10.30.21, poste nommé.
        var html = await (await u.Client(RolesApi.RH).GetAsync(Fiche(1001))).Content.ReadAsStringAsync();
        Assert.Contains("Dernier poste", html);
        Assert.Contains("Conseil 1 · 10.10.30.21", html);
    }

    [Fact]
    public async Task Liste_montre_l_adresse_ip_et_met_en_evidence_un_poste_inconnu()
    {
        await using var u = AvecPostes();
        var c = u.Client(RolesApi.RH);
        // 1011 (compta.03) s'est connecté depuis un poste que la configuration ne connaît pas.
        var inconnu = await (await c.GetAsync("/RH/Employes?q=compta.03")).Content.ReadAsStringAsync();
        Assert.Contains("192.168.1.77", inconnu);
        Assert.Matches(@"<span[^>]*>\s*poste inconnu\s*</span>", inconnu);

        var connu = await (await c.GetAsync("/RH/Employes?q=conseiller.03")).Content.ReadAsStringAsync();
        Assert.Contains("10.10.30.21", connu);
        Assert.Contains("Conseil 1", connu);
        Assert.DoesNotContain("poste inconnu", connu);
    }

    [Fact]
    public async Task Fiche_sans_connexion_n_affiche_pas_de_poste()
    {
        // 1007 (guichet.04) n'a jamais ouvert de session : ni adresse ni poste.
        var html = await (await usine.Client(RolesApi.RH).GetAsync(Fiche(1007))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Dernier poste", html);
        Assert.Contains("jamais", html);
    }

    [Fact]
    public async Task Fiche_et_employe_inconnu()
    {
        var c = usine.Client(RolesApi.RH);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Fiche(1001))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/RH/Employes/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Creation_avec_mot_de_passe_provisoire_affiche_une_seule_fois()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        const string url = "/RH/Employes/Nouveau";
        var jeton = await Formulaires.JetonAsync(c, url);
        var champs = new[] { ("Nom", "Aïcha Dossou"), ("Matricule", "CNS-010"), ("Login", "conseiller.10"), ("Role", "conseil"), ("Mode", "provisoire"), ("Cle", Guid.NewGuid().ToString()) };
        var v = await c.PostAsync(url + "?handler=Verifier", Formulaires.Champs(jeton, champs));
        Assert.Contains("fenetre-verification", await v.Content.ReadAsStringAsync());
        var r = await c.PostAsync(url + "?handler=Confirmer", Formulaires.Champs(jeton, champs));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var page = await c.GetAsync(url);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("mot-de-passe-provisoire", html);
        // Aucun cache (ni retour arrière) ne doit garder la page qui montre le mot de passe.
        Assert.Contains("no-store", page.Headers.CacheControl!.ToString());
        Assert.DoesNotContain("mot-de-passe-provisoire", await (await c.GetAsync(url)).Content.ReadAsStringAsync());
        // Même matricule : doublon signalé.
        var d = await c.PostAsync(url + "?handler=Confirmer", Formulaires.Champs(jeton, champs.SkipLast(1).Append(("Cle", Guid.NewGuid().ToString())).ToArray()));
        Assert.Contains("déjà utilisé", await d.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Desactivation_puis_reactivation_avec_motif()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        var fenetre = await (await c.GetAsync(Fiche(1001) + "?decision=desactiver")).Content.ReadAsStringAsync();
        Assert.Contains("fenetre-employe", fenetre);
        var jeton = await Formulaires.JetonAsync(c, Fiche(1001));

        var sans = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "desactiver"), ("Motif", "court")));
        Assert.Contains("Cochez la case pour confirmer.", await sans.Content.ReadAsStringAsync());

        var ok = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "desactiver"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        var re = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "reactiver"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, re.StatusCode);
    }

    [Fact]
    public async Task Changement_de_role_avec_choix_obligatoire_et_motif()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        var lien = Fiche(1001) + "?decision=role";
        Assert.Contains(lien, await (await c.GetAsync(Fiche(1001))).Content.ReadAsStringAsync());
        var fenetre = await (await c.GetAsync(lien)).Content.ReadAsStringAsync();
        Assert.Contains("value=\"guichet\"", fenetre);
        Assert.DoesNotContain("value=\"conseil\"", fenetre); // son rôle actuel
        Assert.DoesNotContain("value=\"admin\"", fenetre);
        Assert.DoesNotContain("value=\"comptabilite\"", fenetre); // réservés à l'administrateur
        var jeton = await Formulaires.JetonAsync(c, Fiche(1001));
        Task<HttpResponseMessage> Envoyer(params (string, string)[] champs) =>
            c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, [("decision", "role"), ("Motif", Motif), ("Confirme", "true"), .. champs]));

        foreach (var champs in new (string, string)[][] { [], [("Role", "admin")] })
        {
            var refus = await Envoyer(champs);
            Assert.Equal(HttpStatusCode.OK, refus.StatusCode);
            Assert.Contains("Choisissez le nouveau rôle.", System.Net.WebUtility.HtmlDecode(await refus.Content.ReadAsStringAsync()));
        }

        Assert.Equal(HttpStatusCode.Redirect, (await Envoyer(("Role", "guichet"))).StatusCode);
        var fiche = System.Net.WebUtility.HtmlDecode(await (await c.GetAsync(Fiche(1001))).Content.ReadAsStringAsync());
        Assert.Contains("Rôle changé", fiche);
        Assert.Contains("Changement de rôle", fiche);
        Assert.Contains("Motif : " + Motif, fiche);
    }

    [Fact]
    public async Task Sans_jeton_antiforgery_refuse()
    {
        var r = await usine.Client(RolesApi.RH).PostAsync(Fiche(1001), new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Fiche_affiche_l_etat_du_second_facteur()
    {
        var c = usine.Client(RolesApi.RH);
        Assert.Contains("Second facteur : actif", await (await c.GetAsync(Fiche(1001))).Content.ReadAsStringAsync());
        Assert.Contains("Second facteur : bloqué", System.Net.WebUtility.HtmlDecode(await (await c.GetAsync(Fiche(1011))).Content.ReadAsStringAsync()));
        Assert.Contains("Second facteur : à enrôler", System.Net.WebUtility.HtmlDecode(await (await c.GetAsync(Fiche(1007))).Content.ReadAsStringAsync()));
    }

    [Theory]
    [InlineData("mot-de-passe", "Réinitialiser le mot de passe", RolesApi.RH)]
    [InlineData("second-facteur", "Réinitialiser le second facteur", RolesApi.Administrateur)]
    public async Task Fenetre_de_reinitialisation_avec_motif_et_confirmation(string decision, string titre, string role)
    {
        var c = usine.Client(role);
        var html = await (await c.GetAsync(Fiche(1001) + "?decision=" + decision)).Content.ReadAsStringAsync();
        Assert.Contains("fenetre-employe", html);
        Assert.Contains(titre, System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("name=\"Motif\"", html);
        Assert.Contains("name=\"Confirme\"", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.Comptable)]
    public async Task Reinitialisation_refusee_aux_autres_roles(string role)
    {
        var c = usine.Client(role);
        Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync(Fiche(1001) + "?decision=second-facteur")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(Fiche(1001), new FormUrlEncodedContent(new Dictionary<string, string> { ["decision"] = "second-facteur" }))).StatusCode);
    }

    [Theory]
    [InlineData("mot-de-passe")]
    [InlineData("second-facteur")]
    public async Task Reinitialisation_sans_jeton_antiforgery_refusee(string decision)
    {
        var r = await usine.Client(RolesApi.RH).PostAsync(Fiche(1001), new FormUrlEncodedContent(new Dictionary<string, string> { ["decision"] = decision, ["Motif"] = Motif, ["Confirme"] = "true" }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Theory]
    [InlineData("mot-de-passe", RolesApi.RH)]
    [InlineData("second-facteur", RolesApi.Administrateur)]
    public async Task Reinitialisation_exige_motif_et_confirmation(string decision, string role)
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(role);
        var jeton = await Formulaires.JetonAsync(c, Fiche(1001));

        var court = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", decision), ("Motif", "court"), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.OK, court.StatusCode);
        Assert.Contains("aria-invalid=\"true\"", await court.Content.ReadAsStringAsync());

        var sans = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", decision), ("Motif", Motif)));
        Assert.Equal(HttpStatusCode.OK, sans.StatusCode);
        Assert.Contains("Cochez la case pour confirmer.", await sans.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reinitialisation_du_second_facteur_redirige_et_remet_le_compte_a_enroler()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur); // réservé à l'administrateur
        var jeton = await Formulaires.JetonAsync(c, Fiche(1011));

        var r = await c.PostAsync(Fiche(1011), Formulaires.Champs(jeton, ("decision", "second-facteur"), ("Motif", Motif), ("Confirme", "true")));

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(Fiche(1011), r.Headers.Location!.OriginalString);
        var page = await c.GetAsync(Fiche(1011));
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("Second facteur : à enrôler", System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("Second facteur réinitialisé", System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("Réinitialisation du second facteur", System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("Motif : " + Motif, System.Net.WebUtility.HtmlDecode(html));
    }

    [Fact]
    public async Task Reinitialisation_du_mot_de_passe_affiche_un_nouveau_mot_de_passe_une_seule_fois_sans_cache()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        var jeton = await Formulaires.JetonAsync(c, Fiche(1001));

        var r = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "mot-de-passe"), ("Mode", "provisoire"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var page = await c.GetAsync(Fiche(1001));
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("mot-de-passe-provisoire", html);
        Assert.Contains("no-store", page.Headers.CacheControl!.ToString());
        Assert.Contains("pas encore choisi par l'employé", System.Net.WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("mot-de-passe-provisoire", await (await c.GetAsync(Fiche(1001))).Content.ReadAsStringAsync());

        // Mot de passe perdu : on en tire un autre.
        var encore = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "mot-de-passe"), ("Mode", "provisoire"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, encore.StatusCode);
        Assert.Contains("mot-de-passe-provisoire", await (await c.GetAsync(Fiche(1001))).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reinitialisation_d_un_administrateur_par_la_rh_est_refusee()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        var jeton = await Formulaires.JetonAsync(c, Fiche(1016));

        var fenetre = await (await c.GetAsync(Fiche(1016) + "?decision=second-facteur")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("fenetre-employe", fenetre);

        var r = await c.PostAsync(Fiche(1016), Formulaires.Champs(jeton, ("decision", "second-facteur"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("seul un administrateur", System.Net.WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()).ToLowerInvariant());
    }

    [Fact]
    public async Task La_rh_ne_voit_ni_ne_fait_la_reinitialisation_du_second_facteur()
    {
        await using var u = new UsineBackOffice();
        var rh = u.Client(RolesApi.RH);
        var fiche = System.Net.WebUtility.HtmlDecode(await (await rh.GetAsync(Fiche(1001))).Content.ReadAsStringAsync());
        Assert.Contains("Réinitialiser le mot de passe", fiche);
        Assert.DoesNotContain("decision=second-facteur", fiche);
        Assert.Contains("La réinitialisation du second facteur est réservée à un administrateur.", fiche);
        Assert.DoesNotContain("fenetre-employe", await (await rh.GetAsync(Fiche(1001) + "?decision=second-facteur")).Content.ReadAsStringAsync());

        var jeton = await Formulaires.JetonAsync(rh, Fiche(1001));
        var r = await rh.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "second-facteur"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Seul un administrateur peut réinitialiser le second facteur", System.Net.WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Contains("Second facteur : actif", System.Net.WebUtility.HtmlDecode(await (await rh.GetAsync(Fiche(1001))).Content.ReadAsStringAsync()));

        var admin = System.Net.WebUtility.HtmlDecode(await (await u.Client(RolesApi.Administrateur).GetAsync(Fiche(1001))).Content.ReadAsStringAsync());
        Assert.Contains("decision=second-facteur", admin);
    }

    [Fact]
    public async Task La_rh_ne_reinitialise_pas_le_mot_de_passe_d_un_compte_a_enroler()
    {
        await using var u = new UsineBackOffice();
        var rh = u.Client(RolesApi.RH);
        var fiche = System.Net.WebUtility.HtmlDecode(await (await rh.GetAsync(Fiche(1007))).Content.ReadAsStringAsync()); // guichet.04, à enrôler
        Assert.Contains("Compte jamais utilisé : envoyez un nouveau lien si le premier a expiré.", fiche);
        // Seul le lien est proposé : la RH ne doit pas connaître le mot de passe d'un compte à enrôler.
        var fenetre = await (await rh.GetAsync(Fiche(1007) + "?decision=mot-de-passe")).Content.ReadAsStringAsync();
        Assert.Contains("value=\"lien\"", fenetre);
        Assert.DoesNotContain("value=\"provisoire\"", fenetre);

        var jeton = await Formulaires.JetonAsync(rh, Fiche(1007));
        var r = await rh.PostAsync(Fiche(1007), Formulaires.Champs(jeton, ("decision", "mot-de-passe"), ("Mode", "provisoire"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.DoesNotContain("mot-de-passe-provisoire", html);
        Assert.Contains("seul un administrateur peut réinitialiser le mot de passe", System.Net.WebUtility.HtmlDecode(html));

        Assert.Contains("decision=mot-de-passe",
            System.Net.WebUtility.HtmlDecode(await (await u.Client(RolesApi.Administrateur).GetAsync(Fiche(1007))).Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Creation_par_lien_ne_montre_aucun_mot_de_passe()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        const string url = "/RH/Employes/Nouveau";
        var jeton = await Formulaires.JetonAsync(c, url);
        (string, string)[] Champs(string email) =>
            [("Nom", "Aïcha Dossou"), ("Matricule", "CNS-011"), ("Login", "conseiller.11"), ("Role", "conseil"), ("Mode", "lien"), ("Email", email), ("Cle", Guid.NewGuid().ToString())];

        foreach (var faux in new[] { "", "pas-une-adresse" })
        {
            var refus = await (await c.PostAsync(url + "?handler=Verifier", Formulaires.Champs(jeton, Champs(faux)))).Content.ReadAsStringAsync();
            Assert.DoesNotContain("fenetre-verification", refus);
            Assert.Contains("Email-err", refus, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(url + "?handler=Confirmer", Formulaires.Champs(jeton, Champs("Aicha@mail.bj")))).StatusCode);
        var html = await (await c.GetAsync(url)).Content.ReadAsStringAsync();
        Assert.Contains("aicha@mail.bj", html);
        Assert.Contains("lien-envoye", html);
        Assert.DoesNotContain("mot-de-passe-provisoire", html);
    }

    [Fact]
    public async Task Lien_envoye_depuis_la_fiche_et_adresse_modifiee()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        var jeton = await Formulaires.JetonAsync(c, Fiche(1001));
        async Task<HttpResponseMessage> Envoyer(string fiche, params (string, string)[] champs) =>
            await c.PostAsync(fiche, Formulaires.Champs(jeton, [.. champs, ("Motif", Motif), ("Confirme", "true")]));
        async Task<string> Lire(string fiche) => WebUtility.HtmlDecode(await (await c.GetAsync(fiche)).Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await Envoyer(Fiche(1001), ("decision", "mot-de-passe"))).StatusCode); // aucun mode choisi
        Assert.Equal(HttpStatusCode.Redirect, (await Envoyer(Fiche(1001), ("decision", "mot-de-passe"), ("Mode", "lien"))).StatusCode);
        var html = await Lire(Fiche(1001));
        Assert.Contains(VueFicheEmploye.ToastLien, html);
        Assert.Contains("Envoi d'un lien de mot de passe", html);
        Assert.DoesNotContain("mot-de-passe-provisoire", html);

        // 1006 n'a pas d'adresse : le lien n'est proposé qu'une fois l'adresse ajoutée.
        Assert.DoesNotContain("value=\"lien\"", await Lire(Fiche(1006) + "?decision=mot-de-passe"));
        Assert.Equal(HttpStatusCode.OK, (await Envoyer(Fiche(1006), ("decision", "courriel"), ("Email", "faux"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Envoyer(Fiche(1006), ("decision", "courriel"), ("Email", "n.assogba@mail.bj"))).StatusCode);
        Assert.Contains("n.assogba@mail.bj", await Lire(Fiche(1006)));
        Assert.Contains("value=\"lien\"", await Lire(Fiche(1006) + "?decision=mot-de-passe"));
    }

    [Fact]
    public void Le_role_comptable_n_est_propose_qu_a_l_administrateur()
    {
        Assert.DoesNotContain(RolesApi.Comptable, StarBank.BackOffice.RH.Employes.VueNouvelEmploye.RolesPermis(administrateur: false));
        Assert.DoesNotContain(RolesApi.Administrateur, StarBank.BackOffice.RH.Employes.VueNouvelEmploye.RolesPermis(administrateur: false));
        Assert.Contains(RolesApi.Comptable, StarBank.BackOffice.RH.Employes.VueNouvelEmploye.RolesPermis(administrateur: true));
        Assert.Null(StarBank.BackOffice.RH.Employes.VueNouvelEmploye.LireRole("comptabilite", administrateur: false));
    }

    [Fact]
    public async Task Panne_de_lapi_affiche_letat_derreur()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var r = await u.Client(RolesApi.RH).GetAsync("/RH/Employes");
        Assert.Contains("INC-", await r.Content.ReadAsStringAsync());
    }
}
