extern alias HoteBackOffice;

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Contrats.Tests;

/// <summary>
/// Le back-office entier devant l'API Core entière, sans aucun client factice : connexion par le vrai formulaire, second facteur,
/// cookie, jeton, puis chaque écran du métier.
/// </summary>
public partial class EcransContreApiTests
{
    private sealed class UsineBackOffice(UsineApi api) : WebApplicationFactory<HoteBackOffice::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            foreach (var (cle, valeur) in new Dictionary<string, string>
                     {
                         ["ApiCore:BaseUrl"] = "https://api-core.test/",
                         ["BackOffice:Postes:ExigerReseauInterne"] = "false", // TestServer ne fournit pas d'adresse distante
                         ["BackOffice:Connexion:TentativesParMinute"] = "1000",
                         ["Serilog:MinimumLevel:Default"] = "Warning",
                     }) builder.UseSetting(cle, valeur);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(api.Horloge);
                // Le seul remplacement : le réseau. Tout appel arrive à l'API en mémoire.
                services.PostConfigureAll<HttpClientFactoryOptions>(o =>
                    o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = api.Server.CreateHandler()));
            });
        }

        public HttpClient Navigateur() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
    }

    private static async Task<HttpResponseMessage> EnvoyerAsync(HttpClient navigateur, string page, string cible, params (string, string)[] champs)
    {
        var html = await navigateur.GetStringAsync(page);
        var jeton = JetonFormulaire().Match(html);
        Assert.True(jeton.Success, "Formulaire introuvable dans " + page);
        return await navigateur.PostAsync(cible, new FormUrlEncodedContent(champs
            .Append(("__RequestVerificationToken", WebUtility.HtmlDecode(jeton.Groups[1].Value)))
            .Select(c => new KeyValuePair<string, string>(c.Item1, c.Item2))));
    }

    private static async Task ConnecterAsync(HttpClient navigateur, UsineApi api, string login)
    {
        var etape1 = await EnvoyerAsync(navigateur, "/Connexion", "/Connexion", ("Identifiant", login), ("MotDePasse", UsineApi.MotDePasse));
        Assert.Equal(HttpStatusCode.Redirect, etape1.StatusCode);
        var etape2 = await EnvoyerAsync(navigateur, "/Connexion", "/Connexion?handler=Code", ("Code", await api.CodeValideAsync(login)));
        Assert.Equal((HttpStatusCode.Redirect, "/"), (etape2.StatusCode, etape2.Headers.Location?.OriginalString));
    }

    [Theory]
    [InlineData(Role.Guichetier, "/Guichet/Caisse", "/Guichet/Comptes", "/Guichet/Comptes?q=adjovi", "/Guichet/Journal", "/Guichet/Operation?sens=depot", "/Aide", "/Notifications")]
    [InlineData(Role.Conseiller, "/", "/?periode=annee", "/Conseil/Clients", "/Conseil/Clients/{client}", "/Conseil/Clients/{client}/Modifier", "/Conseil/Clients/Nouveau",
        "/Conseil/Clients/OuvrirCompte", "/Conseil/Comptes", "/Conseil/Comptes/{compte}", "/Conseil/AccesEnLigne",
        "/Conseil/Ouvertures", "/Conseil/Clients/Nouveau?demande={ouverture}", "/Notifications")]
    [InlineData(Role.Comptable, "/Comptabilite/TransactionsEnAttente", "/Comptabilite/Historique", "/Comptabilite/EtatDuJour", "/Notifications")]
    [InlineData(Role.RH, "/RH/Employes", "/RH/Employes/Nouveau", "/RH/Employes/{employe}", "/Notifications")]
    [InlineData(Role.Administrateur, "/", "/Administration/TableauDeBord", "/Administration/Journal", "/Administration/Parametres", "/Administration/Postes",
        "/Administration/VerifierExport", "/Guichet/Caisse", "/Conseil/Clients", "/Conseil/Comptes", "/Conseil/AccesEnLigne", "/Conseil/Ouvertures",
        "/Comptabilite/TransactionsEnAttente", "/RH/Employes", "/Notifications", "/MesParametres")]
    public async Task Chaque_ecran_s_affiche_avec_les_donnees_de_l_API(Role role, params string[] ecrans)
    {
        await using var api = new UsineApi();
        var employe = await api.AjouterEmployeAsync("employe.01", role);
        var compte = await api.AjouterCompteAsync("Koffi", "Adjovi");
        var ouverture = ClientsContreApiTests.Ouverture(api, "DEM-ECRAN");
        await api.BaseAsync(async db =>
        {
            db.DemandesOuverture.Add(ouverture);
            (await db.Clients.FindAsync(compte.ClientId))!.ConseillerId = employe.Id;
            return await db.SaveChangesAsync();
        });
        await using var backOffice = new UsineBackOffice(api);
        using var navigateur = backOffice.Navigateur();
        await ConnecterAsync(navigateur, api, "employe.01");

        foreach (var ecran in ecrans)
        {
            var url = ecran.Replace("{client}", compte.ClientId.ToString()).Replace("{compte}", compte.NumeroCompte).Replace("{employe}", employe.Id.ToString())
                .Replace("{ouverture}", ouverture.Id.ToString());
            var reponse = await navigateur.GetAsync(url);
            var html = await reponse.Content.ReadAsStringAsync();
            Assert.True(reponse.StatusCode == HttpStatusCode.OK, $"{url} : {(int)reponse.StatusCode} {reponse.Headers.Location}");
            Assert.False(html.Contains("bandeau-err") || html.Contains("INC-"), $"{url} affiche une erreur de l'API");
        }
    }

    [Fact]
    public async Task Une_session_fermee_dans_l_API_ramene_a_la_connexion()
    {
        await using var api = new UsineApi();
        await api.AjouterEmployeAsync("conseil.01", Role.Conseiller);
        await using var backOffice = new UsineBackOffice(api);
        using var navigateur = backOffice.Navigateur();
        await ConnecterAsync(navigateur, api, "conseil.01");
        await api.BaseAsync(async db =>
        {
            foreach (var s in db.Sessions) db.Sessions.Remove(s);
            return await db.SaveChangesAsync();
        });

        var reponse = await navigateur.GetAsync("/Conseil/Clients");

        Assert.Equal("/Connexion?motif=session-fermee", reponse.Headers.Location?.OriginalString);
    }

    /// <summary>Le premier geste après le déploiement : l'administrateur d'amorçage a un mot de passe provisoire.</summary>
    [Fact]
    public async Task Le_premier_administrateur_change_son_mot_de_passe_provisoire_puis_entre()
    {
        const string nouveau = "Phrase-secrete-neuve-2027";
        await using var api = new UsineApi();
        await api.AjouterEmployeAsync("admin", Role.Administrateur, e => e.DoitChangerMotDePasse = true);
        await using var backOffice = new UsineBackOffice(api);
        using var navigateur = backOffice.Navigateur();

        await EnvoyerAsync(navigateur, "/Connexion", "/Connexion", ("Identifiant", "admin"), ("MotDePasse", UsineApi.MotDePasse));
        var code = await EnvoyerAsync(navigateur, "/Connexion", "/Connexion?handler=Code", ("Code", await api.CodeValideAsync("admin")));
        Assert.Equal("/ChangerMotDePasse", code.Headers.Location?.OriginalString);
        var change = await EnvoyerAsync(navigateur, "/ChangerMotDePasse", "/ChangerMotDePasse",
            ("AncienMotDePasse", UsineApi.MotDePasse), ("NouveauMotDePasse", nouveau), ("Confirmation", nouveau));
        Assert.Equal(HttpStatusCode.Redirect, change.StatusCode);

        await EnvoyerAsync(navigateur, "/Connexion", "/Connexion", ("Identifiant", "admin"), ("MotDePasse", nouveau));
        var entree = await EnvoyerAsync(navigateur, "/Connexion", "/Connexion?handler=Code", ("Code", await api.CodeValideAsync("admin")));
        Assert.Equal("/", entree.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await navigateur.GetAsync("/Administration/TableauDeBord")).StatusCode);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex JetonFormulaire();
}
