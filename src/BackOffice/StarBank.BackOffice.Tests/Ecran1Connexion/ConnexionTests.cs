using Microsoft.Extensions.Configuration;
using System.Net;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.Securite;
using StarBank.BackOffice.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace StarBank.BackOffice.Tests.Ecran1Connexion;

public class ConnexionValidationTests
{
    [Theory]
    [InlineData(new[] { "4", "7", "0", "2", "1", "3" }, "470213")]
    [InlineData(new[] { " 4", "7", "0", "2", "1", "3 " }, "470213")]
    [InlineData(new[] { "4", "7", "0", "2", "1" }, null)]
    [InlineData(new[] { "4", "7", "0", "2", "1", "" }, null)]
    [InlineData(new[] { "4", "7", "0", "2", "1", "x" }, null)]
    [InlineData(new[] { "4", "7", "0", "2", "1", "٣" }, null)] // chiffre arabe-indien : refusé
    [InlineData(new[] { "47", "0", "2", "1", "3", "" }, null)]
    public void Le_code_doit_compter_exactement_six_chiffres(string[] cases, string? attendu) =>
        Assert.Equal(attendu, ConnexionModel.CodeSaisi(cases));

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
    private static (string, string)[] Saisie(string login, string mdp, string code, bool seSouvenir = true) =>
    [
        ("Identifiant", login), ("MotDePasse", mdp),
        .. code.Select(c => ("Chiffres", c.ToString())),
        ("SeSouvenir", seSouvenir ? "true" : "false"), ("SeSouvenir", "false"),
    ];

    private async Task<HttpResponseMessage> SeConnecterAsync(HttpClient client, string login, string mdp, string code, string url = "/Connexion", bool seSouvenir = true)
    {
        var jeton = await Formulaires.JetonAsync(client, url);
        return await client.PostAsync(url, Formulaires.Champs(jeton, Saisie(login, mdp, code, seSouvenir)));
    }

    [Fact]
    public async Task La_page_reprend_les_textes_de_la_maquette()
    {
        var reponse = await usine.Client().GetAsync("/Connexion");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        foreach (var texte in new[]
                 {
                     "Se connecter", "Identifiant employé", "Mot de passe oublié ?", "Code de l'application d'authentification",
                     "Se souvenir de l'identifiant sur ce poste", "cinq métiers.", "CHAQUE CONNEXION EST JOURNALISÉE",
                     "de session au plus, puis reconnexion", "ex. conseiller.02"
                 })
            Assert.Contains(texte, html);
        Assert.Equal(6, System.Text.RegularExpressions.Regex.Matches(html, "name=\"Chiffres\"").Count);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Une_connexion_reussie_ouvre_une_session_par_cookie_securise()
    {
        var client = usine.Client();
        var reponse = await SeConnecterAsync(client, "conseiller.02", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/", reponse.Headers.Location!.OriginalString);
        var session = Assert.Single(reponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-starbank="));
        Assert.Contains("httponly", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", session, StringComparison.OrdinalIgnoreCase);

        var identifiant = Assert.Single(reponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith(ConnexionModel.CookieIdentifiant + "="));
        Assert.Contains("conseiller.02", identifiant);
        Assert.Contains("httponly", identifiant, StringComparison.OrdinalIgnoreCase);

        // La session donne accès aux pages protégées, et le menu affiche l'employé.
        var accueil = await client.GetAsync("/AVenir");
        Assert.Equal(HttpStatusCode.OK, accueil.StatusCode);
        var html = WebUtility.HtmlDecode(await accueil.Content.ReadAsStringAsync());
        Assert.Contains("A. Hounkpè", html);
        Assert.Contains("Expire dans 7 h 59", html);
    }

    [Theory]
    [InlineData("conseiller.02", "mauvais-mot-de-passe", UsineBackOffice.CodeDemo)]
    [InlineData("inconnu.99", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo)]
    [InlineData("conseiller.02", UsineBackOffice.MotDePasseDemo, "000000")]
    [InlineData("conseiller.02", UsineBackOffice.MotDePasseDemo, "12a456")]
    [InlineData("", "", "")]
    public async Task Tout_echec_donne_le_meme_message_generique(string login, string mdp, string code)
    {
        var reponse = await SeConnecterAsync(usine.Client(), login, mdp, code);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains(ConnexionModel.MessageRefus, html);
        Assert.DoesNotContain("__Host-starbank=", string.Join(";", reponse.Headers.TryGetValues("Set-Cookie", out var c) ? c : []));
        Assert.DoesNotContain(UsineBackOffice.MotDePasseDemo, html); // jamais réaffiché
    }

    [Fact]
    public async Task Un_mot_de_passe_provisoire_ne_donne_pas_de_session()
    {
        var reponse = await SeConnecterAsync(usine.Client(), "conseiller.09", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo);
        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("mot de passe est provisoire", html);
    }

    [Fact]
    public async Task Le_retour_ne_redirige_jamais_hors_du_back_office()
    {
        var reponse = await SeConnecterAsync(usine.Client(), "compta.01", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo,
            "/Connexion?retour=https%3A%2F%2Fexemple.test%2F");
        Assert.Equal("/", reponse.Headers.Location!.OriginalString);

        var interne = await SeConnecterAsync(usine.Client(), "compta.01", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo,
            "/Connexion?retour=%2FAVenir%3Fecran%3DHistorique");
        Assert.Equal("/AVenir?ecran=Historique", interne.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Sans_se_souvenir_le_cookie_d_identifiant_est_efface()
    {
        var reponse = await SeConnecterAsync(usine.Client(), "conseiller.02", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo, seSouvenir: false);
        var cookie = Assert.Single(reponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith(ConnexionModel.CookieIdentifiant + "="));
        Assert.Contains("expires=Thu, 01 Jan 1970", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Le_formulaire_exige_le_jeton_antiforgery()
    {
        var reponse = await usine.Client().PostAsync("/Connexion", new FormUrlEncodedContent(
            Saisie("conseiller.02", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo).Select(c => new KeyValuePair<string, string>(c.Item1, c.Item2))));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task La_deconnexion_ferme_la_session()
    {
        var client = usine.Client();
        await SeConnecterAsync(client, "conseiller.02", UsineBackOffice.MotDePasseDemo, UsineBackOffice.CodeDemo);
        var jeton = await Formulaires.JetonAsync(client, "/AVenir");
        var sortie = await client.PostAsync("/Deconnexion", Formulaires.Champs(jeton));
        Assert.Equal("/Connexion", sortie.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/AVenir")).StatusCode);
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
        var html = await (await client.PostAsync("/Connexion", Formulaires.Champs(jeton,
            ("Identifiant", "conseiller.02"), ("MotDePasse", UsineBackOffice.MotDePasseDemo),
            ("Chiffres", "4"), ("Chiffres", "7"), ("Chiffres", "0"), ("Chiffres", "2"), ("Chiffres", "1"), ("Chiffres", "3")))).Content.ReadAsStringAsync();
        html = WebUtility.HtmlDecode(html);
        Assert.Contains("Hors réseau interne", html);
        Assert.Contains("accès réservé au réseau interne", html);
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
