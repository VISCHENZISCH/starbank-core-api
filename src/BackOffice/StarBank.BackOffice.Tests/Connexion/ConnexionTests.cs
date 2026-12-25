using Microsoft.Extensions.Configuration;
using System.Net;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.Securite;
using StarBank.BackOffice.Tests.Cache;
using StarBank.BackOffice.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace StarBank.BackOffice.Tests.Connexion;

public class ConnexionValidationTests
{
    [Theory]
    [InlineData("470213", "470213")]
    [InlineData("470 213", "470213")]
    [InlineData(" 470213 ", "470213")]
    [InlineData("47021", null)]
    [InlineData("4702134", null)]
    [InlineData("47021x", null)]
    [InlineData("47021٣", null)] // chiffre arabe-indien : refusé
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Le_code_doit_compter_exactement_six_chiffres(string? saisie, string? attendu) =>
        Assert.Equal(attendu, ConnexionModel.CodeSaisi(saisie));

    [Theory]
    [InlineData("10.10.30.22", true)]
    [InlineData("10.10.31.5", false)]
    [InlineData("::ffff:10.10.30.22", true)]
    public void Seul_le_reseau_de_l_agence_est_interne(string ip, bool interne)
    {
        var reseau = new ReseauInterne(Options.Create(new PosteOptions
        {
            ReseauxInternes = ["10.10.30.0/24"],
            Noms = [new NomPoste { Adresse = "10.10.30.22", Nom = "poste-conseiller-01" }]
        }));
        var poste = reseau.Identifier(IPAddress.Parse(ip));
        Assert.Equal(interne, poste.Interne);
        if (ip.EndsWith("10.10.30.22")) Assert.Equal("poste-conseiller-01", poste.Nom);
    }
}

public class NomPosteIpv6Tests
{
    [Theory]
    [InlineData("::1", "127.0.0.1", true)]
    [InlineData("127.0.0.1", "::1", true)]
    [InlineData("10.10.30.21", "10.10.30.21", true)]
    [InlineData("10.10.30.21", "10.10.30.22", false)]
    [InlineData("127.0.0.1", "10.10.30.21", false)]
    [InlineData("—", "127.0.0.1", false)]
    public async Task Meme_poste_seule_la_machine_locale_a_deux_adresses(string a, string b, bool attendu)
    {
        Assert.Equal(attendu, ReseauInterne.MemePoste(a, b));
        var attentes = new ConnexionsEnAttente(OutilsCache.EnMemoire());
        var id = await attentes.OuvrirAsync(new Defi { Employe = FakeAuthApi.Employes[0] }, a);
        Assert.Equal(attendu, await attentes.LireAsync(id, b) is not null);
    }

    [Fact]
    public void Un_poste_IPv6_est_nomme_depuis_la_configuration()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Postes:Noms:0:Adresse"] = "::1",
            ["Postes:Noms:0:Nom"] = "poste-local",
            ["Postes:ReseauxInternes:0"] = "::1/128",
        }).Build();
        var options = new PosteOptions();
        Microsoft.Extensions.Configuration.ConfigurationBinder.Bind(config.GetSection("Postes"), options);
        var poste = new ReseauInterne(Options.Create(options)).Identifier(IPAddress.IPv6Loopback);
        Assert.Equal("poste-local", poste.Nom);
        Assert.True(poste.Interne);
    }
}

public class ConnexionIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Page = "/Connexion";

    private static string AvecHandler(string url, string handler) =>
        url + (url.Contains('?') ? "&" : "?") + "handler=" + handler;

    private static string Html(string brut) => WebUtility.HtmlDecode(brut);

    private static string Cookies(HttpResponseMessage r) =>
        string.Join("\n", r.Headers.TryGetValues("Set-Cookie", out var c) ? c : []);

    /// <summary>Étape 1 : identifiant et mot de passe.</summary>
    private static async Task<HttpResponseMessage> MotDePasseAsync(HttpClient client, string login, string mdp, string url = Page)
    {
        var jeton = await Formulaires.JetonAsync(client, url);
        return await client.PostAsync(url, Formulaires.Champs(jeton,
            ("Identifiant", login), ("MotDePasse", mdp)));
    }

    /// <summary>Étape 2 : le code, case par case.</summary>
    private static async Task<HttpResponseMessage> CodeAsync(HttpClient client, string code, string url = Page)
    {
        var jeton = await Formulaires.JetonAsync(client, url);
        return await client.PostAsync(AvecHandler(url, "Code"),
            Formulaires.Champs(jeton, ("Code", code)));
    }

    private static async Task<HttpResponseMessage> SeConnecterAsync(HttpClient client, string login, string code, string url = Page)
    {
        var etape1 = await MotDePasseAsync(client, login, UsineBackOffice.MotDePasseDemo, url);
        Assert.Equal(HttpStatusCode.Redirect, etape1.StatusCode);
        return await CodeAsync(client, code, url);
    }

    [Fact]
    public async Task L_etape_1_demande_seulement_l_identifiant_et_le_mot_de_passe()
    {
        var reponse = await usine.Client().GetAsync(Page);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Html(await reponse.Content.ReadAsStringAsync());
        foreach (var texte in new[]
                 {
                     "Se connecter", "Accès réservé au personnel de l'entreprise.", "Identifiant employé", "Mot de passe oublié ?",
                     "ex. conseiller.02", "Continuer", "Mot de passe oublié ?"
                 })
            Assert.Contains(texte, html);
        Assert.DoesNotContain("name=\"Code\"", html);
        foreach (var retire in new[] { "Se souvenir de moi", "name=\"SeSouvenir\"", "cinq métiers.", "Intranet · réseau de l'agence", "CHAQUE CONNEXION EST JOURNALISÉE", "Réseau interne" })
            Assert.DoesNotContain(retire, html);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Redis_en_panne_n_empeche_personne_de_se_connecter()
    {
        await using var sansRedis = new UsineBackOffice();
        sansRedis.Configuration["Redis:Adresse"] = "127.0.0.1:1";
        var client = sansRedis.Client();

        await SeConnecterAsync(client, "conseiller.02", UsineBackOffice.CodeDemo);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Aide")).StatusCode);
    }

    [Fact]
    public async Task Un_mot_de_passe_juste_fait_passer_au_code_sans_ouvrir_de_session()
    {
        var client = usine.Client();
        var etape1 = await MotDePasseAsync(client, "conseiller.02", UsineBackOffice.MotDePasseDemo);
        Assert.Equal(HttpStatusCode.Redirect, etape1.StatusCode);
        var cookies = Cookies(etape1);
        Assert.DoesNotContain("__Host-starbank=", cookies);
        var attente = Assert.Single(etape1.Headers.GetValues("Set-Cookie"), c => c.StartsWith(ConnexionsEnAttente.Cookie + "="));
        Assert.Contains("httponly", attente, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", attente, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", attente, StringComparison.OrdinalIgnoreCase);

        var html = Html(await (await client.GetAsync(Page)).Content.ReadAsStringAsync());
        Assert.Contains("name=\"Code\"", html); // étape 2
        Assert.Contains("Code de vérification", html);
        Assert.Contains("conseiller.02", html);
        Assert.Contains("name=\"Code\"", html);
        Assert.Contains("Modifier", html);
        Assert.DoesNotContain("name=\"MotDePasse\"", html);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Aide")).StatusCode); // toujours pas de session
    }

    [Fact]
    public async Task Le_bon_code_ouvre_une_session_par_cookie_securise()
    {
        var client = usine.Client();
        var reponse = await SeConnecterAsync(client, "conseiller.02", UsineBackOffice.CodeDemo);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/", reponse.Headers.Location!.OriginalString);
        var session = Assert.Single(reponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-starbank="));
        Assert.Contains("httponly", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", session, StringComparison.OrdinalIgnoreCase);

        var identifiant = Assert.Single(reponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith(ConnexionModel.CookieIdentifiant + "="));
        Assert.Contains("conseiller.02", identifiant);
        Assert.Contains("httponly", identifiant, StringComparison.OrdinalIgnoreCase);

        var accueil = await client.GetAsync("/Aide");
        Assert.Equal(HttpStatusCode.OK, accueil.StatusCode);
        var html = Html(await accueil.Content.ReadAsStringAsync());
        Assert.Contains("/avatars/6f1c2a4e-0000-4000-8000-000000000002", html); // conseiller.02
        Assert.Contains("Fin de session dans</span> <strong class=\"session-heure\">7 h 59<", html);
    }

    [Theory]
    [InlineData("conseiller.02", "mauvais-mot-de-passe")]
    [InlineData("inconnu.99", UsineBackOffice.MotDePasseDemo)]
    [InlineData("", "")]
    public async Task Un_identifiant_ou_un_mot_de_passe_faux_donne_le_meme_message(string login, string mdp)
    {
        var reponse = await MotDePasseAsync(usine.Client(), login, mdp);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Html(await reponse.Content.ReadAsStringAsync());
        Assert.Contains(ConnexionModel.MessageRefus, html);
        Assert.Contains("name=\"MotDePasse\"", html); // retour à l'étape 1
        Assert.DoesNotContain("__Host-starbank=", Cookies(reponse));
        Assert.DoesNotContain(ConnexionsEnAttente.Cookie + "=", Cookies(reponse));
        Assert.DoesNotContain(UsineBackOffice.MotDePasseDemo, html); // jamais réaffiché
    }

    [Theory]
    [InlineData("000000")]
    [InlineData("12a456")]
    [InlineData("47021")]
    public async Task Un_code_faux_reste_a_l_etape_2_sans_session(string code)
    {
        var client = usine.Client();
        var reponse = await SeConnecterAsync(client, "conseiller.02", code);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Html(await reponse.Content.ReadAsStringAsync());
        Assert.Contains(ConnexionModel.MessageCodeRefuse, html);
        Assert.Contains("name=\"Code\"", html); // étape 2
        Assert.DoesNotContain("__Host-starbank=", Cookies(reponse));

        // Le bon code passe encore ensuite.
        Assert.Equal(HttpStatusCode.Redirect, (await CodeAsync(client, UsineBackOffice.CodeDemo)).StatusCode);
    }

    [Fact]
    public async Task Apres_cinq_codes_faux_il_faut_repasser_par_le_mot_de_passe()
    {
        var client = usine.Client();
        await MotDePasseAsync(client, "conseiller.02", UsineBackOffice.MotDePasseDemo);
        HttpResponseMessage reponse = null!;
        for (var i = 0; i < ConnexionsEnAttente.EssaisMax; i++)
            reponse = await CodeAsync(client, "000000");
        var html = Html(await reponse.Content.ReadAsStringAsync());
        Assert.Contains(ConnexionModel.MessageTropDEssais, html);
        Assert.Contains("name=\"MotDePasse\"", html); // retour à l'étape 1

        var apres = await CodeAsync(client, UsineBackOffice.CodeDemo);
        Assert.Contains(ConnexionModel.MessageExpire, Html(await apres.Content.ReadAsStringAsync()));
        Assert.DoesNotContain("__Host-starbank=", Cookies(apres));
    }

    [Fact]
    public async Task Le_code_sans_mot_de_passe_prealable_est_refuse()
    {
        var reponse = await CodeAsync(usine.Client(), UsineBackOffice.CodeDemo);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains(ConnexionModel.MessageExpire, Html(await reponse.Content.ReadAsStringAsync()));
        Assert.DoesNotContain("__Host-starbank=", Cookies(reponse));
    }

    /// <summary>La touche Entrée actionne le premier bouton d'envoi du formulaire : ce doit être « Continuer », pas « Modifier ».</summary>
    [Fact]
    public async Task La_touche_Entree_valide_le_code_et_n_annule_pas()
    {
        var client = usine.Client();
        await MotDePasseAsync(client, "conseiller.02", UsineBackOffice.MotDePasseDemo);
        var html = Html(await (await client.GetAsync(Page)).Content.ReadAsStringAsync());

        var formulaire = System.Text.RegularExpressions.Regex.Matches(html, "<form.*?</form>", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Single(f => f.Value.Contains("name=\"Code\"")).Value;
        var envois = System.Text.RegularExpressions.Regex.Matches(formulaire, "<button[^>]*type=\"submit\"[^>]*>")
            .Select(b => b.Value).Where(b => !b.Contains(" form=")).ToList();
        Assert.Contains("cx-continuer", Assert.Single(envois));
        Assert.Contains("form=\"annuler-code\"", html);
        Assert.Matches("<form[^>]*id=\"annuler-code\"[^>]*action=\"/Connexion\\?handler=Annuler\"", html);
    }

    [Fact]
    public async Task Changer_revient_a_l_etape_1()
    {
        var client = usine.Client();
        await MotDePasseAsync(client, "conseiller.02", UsineBackOffice.MotDePasseDemo);
        var jeton = await Formulaires.JetonAsync(client, Page);
        var retour = await client.PostAsync(AvecHandler(Page, "Annuler"), Formulaires.Champs(jeton));
        Assert.Equal(HttpStatusCode.Redirect, retour.StatusCode);
        var html = Html(await (await client.GetAsync(Page)).Content.ReadAsStringAsync());
        Assert.Contains("name=\"MotDePasse\"", html); // retour à l'étape 1
        Assert.Contains(ConnexionModel.MessageExpire, Html(await (await CodeAsync(client, UsineBackOffice.CodeDemo)).Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Un_mot_de_passe_provisoire_ne_donne_pas_de_session()
    {
        var reponse = await SeConnecterAsync(usine.Client(), "conseiller.09", UsineBackOffice.CodeDemo);
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/ChangerMotDePasse", reponse.Headers.Location!.OriginalString);
        Assert.DoesNotContain("__Host-starbank=", Cookies(reponse));
    }

    [Fact]
    public async Task Le_retour_ne_redirige_jamais_hors_du_back_office()
    {
        var reponse = await SeConnecterAsync(usine.Client(), "compta.01", UsineBackOffice.CodeDemo,
            "/Connexion?retour=https%3A%2F%2Fexemple.test%2F");
        Assert.Equal("/", reponse.Headers.Location!.OriginalString);

        var interne = await SeConnecterAsync(usine.Client(), "compta.01", UsineBackOffice.CodeDemo,
            "/Connexion?retour=%2FAide%3Fsujet%3Dhistorique");
        Assert.Equal("/Aide?sujet=historique", interne.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?handler=Code")]
    public async Task Les_deux_etapes_exigent_le_jeton_antiforgery(string handler)
    {
        var reponse = await usine.Client().PostAsync(Page + handler, new FormUrlEncodedContent(
        [
            new("Identifiant", "conseiller.02"), new("MotDePasse", UsineBackOffice.MotDePasseDemo), new("Code", "470213")
        ]));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task La_deconnexion_ferme_la_session()
    {
        var client = usine.Client();
        await SeConnecterAsync(client, "conseiller.02", UsineBackOffice.CodeDemo);
        var jeton = await Formulaires.JetonAsync(client, "/Aide");
        var sortie = await client.PostAsync("/Deconnexion", Formulaires.Champs(jeton));
        Assert.Equal("/Connexion", sortie.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Aide")).StatusCode);
    }
}

public class ConnexionHorsReseauTests
{
    [Fact]
    public async Task Hors_du_reseau_interne_la_connexion_est_refusee()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["BackOffice:Postes:ExigerReseauInterne"] = "true";
        var client = usine.Client();
        var jeton = await Formulaires.JetonAsync(client, "/Connexion");
        var reponse = await client.PostAsync("/Connexion", Formulaires.Champs(jeton,
            ("Identifiant", "conseiller.02"), ("MotDePasse", UsineBackOffice.MotDePasseDemo)));
        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("accès réservé au réseau interne", html);
        Assert.False(reponse.Headers.TryGetValues("Set-Cookie", out var c) && c.Any(v => v.StartsWith(ConnexionsEnAttente.Cookie + "=")));
    }
}

public class LimiteConnexionTests
{
    [Fact]
    public async Task Au_dela_de_dix_envois_par_minute_le_formulaire_est_bloque()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["BackOffice:Connexion:TentativesParMinute"] = LimiteConnexion.TentativesParDefaut.ToString();
        var client = usine.Client();
        var jeton = await Formulaires.JetonAsync(client, "/Connexion");
        var statuts = new List<HttpStatusCode>();
        for (var i = 0; i <= LimiteConnexion.TentativesParDefaut; i++)
            statuts.Add((await client.PostAsync("/Connexion", Formulaires.Champs(jeton, ("Identifiant", "x"), ("MotDePasse", "y")))).StatusCode);
        Assert.All(statuts[..^1], s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuts[^1]);
    }
}
