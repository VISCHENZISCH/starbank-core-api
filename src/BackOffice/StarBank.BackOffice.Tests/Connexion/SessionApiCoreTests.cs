using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Connexion;

/// <summary>
/// Session de l'API Core vue du back-office : la déconnexion ferme la session de l'API, et un jeton refusé en cours de
/// session (fermée par un administrateur, révoquée, expirée) déconnecte l'employé avec un message.
/// </summary>
public class SessionApiCoreTests
{
    private sealed class DeconnexionEspionne(Exception? panne = null) : IDeconnexionApi
    {
        public int Appels { get; private set; }

        public Task DeconnecterAsync(CancellationToken ct)
        {
            Appels++;
            return panne is null ? Task.CompletedTask : Task.FromException(panne);
        }
    }

    /// <summary>Toute lecture de l'Administration rend « jeton refusé », comme une API dont la session a été fermée.</summary>
    private sealed class AdministrationJetonRefuse : IAdministrationApi
    {
        private static Task<T> Refus<T>() => Task.FromException<T>(new JetonRefuseException("Session fermée (test)."));
        public Task<StatistiquesAdmin> LireStatistiquesAsync(CancellationToken ct) => Refus<StatistiquesAdmin>();
        public Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct) => Refus<IReadOnlyList<SessionOuverte>>();
        public Task<IssueFermetureSession> FermerSessionAsync(Guid id, CancellationToken ct) => Refus<IssueFermetureSession>();
        public Task<IssueRevocationSessions> RevoquerSessionsAsync(Guid employeId, CancellationToken ct) => Refus<IssueRevocationSessions>();
        public Task<EchecsConnexion> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct) => Refus<EchecsConnexion>();
        public Task<ConnexionsEmployes> LireConnexionsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<PageAudit> RechercherAuditAsync(RechercheAudit recherche, CancellationToken ct) => Refus<PageAudit>();
        public Task<ExportAudit> ExporterAuditAsync(RechercheAudit recherche, CancellationToken ct) => Refus<ExportAudit>();
        public Task<VerificationExport> VerifierExportAsync(byte[] fichier, CancellationToken ct) => Refus<VerificationExport>();
        public Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct) => Refus<IReadOnlyList<ParametreBanque>>();
    }

    /// <summary>Connexion complète par le vrai cookie (API d'authentification factice).</summary>
    private static async Task<HttpClient> ConnecterAsync(UsineBackOffice usine, string login)
    {
        var client = usine.Client();
        var jeton = await Formulaires.JetonAsync(client, "/Connexion");
        var etape1 = await client.PostAsync("/Connexion", Formulaires.Champs(jeton, ("Identifiant", login), ("MotDePasse", UsineBackOffice.MotDePasseDemo)));
        Assert.Equal(HttpStatusCode.Redirect, etape1.StatusCode);
        jeton = await Formulaires.JetonAsync(client, "/Connexion");
        var etape2 = await client.PostAsync("/Connexion?handler=Code", Formulaires.Champs(jeton, ("Code", UsineBackOffice.CodeDemo)));
        Assert.Equal(HttpStatusCode.Redirect, etape2.StatusCode);
        return client;
    }

    // ---------- Déconnexion ----------

    [Fact]
    public async Task La_deconnexion_ferme_la_session_de_l_API_puis_le_cookie()
    {
        var espion = new DeconnexionEspionne();
        await using var usine = new UsineBackOffice();
        usine.Remplacements.Add(s => s.AddSingleton<IDeconnexionApi>(espion));
        var client = await ConnecterAsync(usine, "conseiller.02");

        var jeton = await Formulaires.JetonAsync(client, "/Aide");
        var sortie = await client.PostAsync("/Deconnexion", Formulaires.Champs(jeton));

        Assert.Equal(1, espion.Appels);
        Assert.Equal("/Connexion", sortie.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Aide")).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Une_API_injoignable_ou_une_session_deja_fermee_n_empechent_pas_la_deconnexion_locale(bool injoignable)
    {
        var espion = new DeconnexionEspionne(injoignable
            ? new ApiCoreException(null, "L'API Core est injoignable.")
            : new JetonRefuseException("Session déjà fermée."));
        await using var usine = new UsineBackOffice();
        usine.Remplacements.Add(s => s.AddSingleton<IDeconnexionApi>(espion));
        var client = await ConnecterAsync(usine, "conseiller.02");

        var jeton = await Formulaires.JetonAsync(client, "/Aide");
        var sortie = await client.PostAsync("/Deconnexion", Formulaires.Champs(jeton));

        Assert.Equal(1, espion.Appels);
        Assert.Equal(HttpStatusCode.Redirect, sortie.StatusCode);
        Assert.Equal("/Connexion", sortie.Headers.Location!.OriginalString);
        var apres = await client.GetAsync("/Aide");
        Assert.Equal(HttpStatusCode.Redirect, apres.StatusCode);
        Assert.Contains("/Connexion", apres.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Le_client_HTTP_poste_la_deconnexion_sur_la_route_de_l_API()
    {
        HttpRequestMessage? recue = null;
        var api = new HttpAuthApi(new HttpClient(new Repondeur(r => { recue = r; return new HttpResponseMessage(HttpStatusCode.NoContent); }))
        {
            BaseAddress = new Uri("https://api-core.test/")
        });

        await api.DeconnecterAsync(CancellationToken.None);

        Assert.Equal(HttpMethod.Post, recue!.Method);
        Assert.Equal("/api/auth/deconnexion", recue.RequestUri!.AbsolutePath);
    }

    // ---------- Jeton refusé en cours de session ----------

    [Fact]
    public async Task Un_jeton_refuse_deconnecte_l_employe_et_le_renvoie_a_la_connexion_avec_un_message()
    {
        await using var usine = new UsineBackOffice();
        usine.Remplacements.Add(s => s.AddSingleton<IAdministrationApi, AdministrationJetonRefuse>());
        var client = await ConnecterAsync(usine, "admin");

        var r = await client.GetAsync("/Administration/TableauDeBord");

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(JetonRefuseMiddleware.UrlConnexion, r.Headers.Location!.OriginalString);
        Assert.Contains(r.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-starbank=;", StringComparison.Ordinal));

        // Le cookie est effacé : la page suivante exige une nouvelle connexion, et la connexion explique pourquoi.
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/Aide")).StatusCode);
        var connexion = WebUtility.HtmlDecode(await (await client.GetAsync(JetonRefuseMiddleware.UrlConnexion)).Content.ReadAsStringAsync());
        Assert.Contains(ConnexionModel.MessageSessionFermee, connexion);
    }

    [Fact]
    public async Task Un_jeton_refuse_pendant_une_requete_htmx_redirige_par_HX_Redirect()
    {
        await using var usine = new UsineBackOffice();
        usine.Remplacements.Add(s => s.AddSingleton<IAdministrationApi, AdministrationJetonRefuse>());
        var client = await ConnecterAsync(usine, "admin");
        client.DefaultRequestHeaders.Add("HX-Request", "true");

        var r = await client.GetAsync("/Administration/Journal?filtre=refus");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(JetonRefuseMiddleware.UrlConnexion, Assert.Single(r.Headers.GetValues("HX-Redirect")));
    }

    [Fact]
    public async Task La_connexion_ordinaire_n_affiche_pas_le_message_de_session_fermee()
    {
        await using var usine = new UsineBackOffice();
        var html = WebUtility.HtmlDecode(await (await usine.Client().GetAsync("/Connexion")).Content.ReadAsStringAsync());
        Assert.DoesNotContain(ConnexionModel.MessageSessionFermee, html);
    }

    // ---------- JetonApiHandler ----------

    private sealed class Repondeur(Func<HttpRequestMessage, HttpResponseMessage> reponse) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(reponse(request));
    }

    private sealed class Accesseur(HttpContext? contexte) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = contexte;
    }

    /// <summary>Employé connecté dont le ticket porte un jeton d'accès.</summary>
    private static HttpContext ContexteConnecte()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationService, AuthentificationAvecJeton>();
        var contexte = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        contexte.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "conseiller.02")], "Test"));
        return contexte;
    }

    private sealed class AuthentificationAvecJeton : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            var proprietes = new AuthenticationProperties();
            proprietes.StoreTokens([new AuthenticationToken { Name = Revendications.NomJeton, Value = "jeton-employe" }]);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(context.User, proprietes, "Test")));
        }
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }

    private static HttpResponseMessage Refus401(bool defiBearer)
    {
        var r = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        if (defiBearer) r.Headers.WwwAuthenticate.Add(new AuthenticationHeaderValue("Bearer", "error=\"invalid_token\""));
        return r;
    }

    private static HttpClient Client(HttpContext? contexte, HttpResponseMessage reponse) =>
        new(new JetonApiHandler(new Accesseur(contexte)) { InnerHandler = new Repondeur(_ => reponse) });

    [Fact]
    public async Task Le_handler_leve_JetonRefuse_sur_un_401_Bearer_quand_il_a_pose_le_jeton()
    {
        using var client = Client(ContexteConnecte(), Refus401(defiBearer: true));
        await Assert.ThrowsAsync<JetonRefuseException>(() => client.GetAsync("https://api-core.test/api/admin/sessions"));
    }

    [Fact]
    public async Task Un_401_sans_defi_Bearer_reste_une_reponse_ordinaire()
    {
        // Ancien mot de passe faux, identifiants refusés : l'API répond 401 sans contester le jeton.
        using var client = Client(ContexteConnecte(), Refus401(defiBearer: false));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("https://api-core.test/api/auth/mot-de-passe")).StatusCode);
    }

    [Fact]
    public async Task Sans_employe_connecte_un_401_Bearer_n_est_pas_un_jeton_refuse()
    {
        // Connexion en cours : aucun jeton posé, le 401 se traite comme une réponse de l'API.
        using var client = Client(new DefaultHttpContext(), Refus401(defiBearer: true));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("https://api-core.test/api/auth/connexion")).StatusCode);
    }
}
