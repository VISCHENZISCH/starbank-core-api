using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Connexion;

/// <summary>Faux service d'authentification : enrôlement, code accepté fixe, blocage à la demande.</summary>
internal sealed class AuthEnrolement : IAuthApi, ISecondFacteurApi
{
    public const string Secret = "JBSWY3DPEHPK3PXP";
    public const string CodeJuste = "123456";
    public const string JetonDefi = "jeton-de-defi-secret-ne-jamais-afficher";

    public bool Bloque { get; init; }
    public List<string> Codes { get; } = [];

    public Task<Defi?> ConnexionAsync(string login, string motDePasse, CancellationToken ct) =>
        Task.FromResult<Defi?>(new Defi
        {
            Jeton = JetonDefi,
            Expiration = DateTime.UtcNow.AddMinutes(5),
            Etape = EtapesConnexion.Enrolement,
            Employe = FakeAuthApi.Employes[0],
            Enrolement = new EnrolementApi { Secret = Secret, Uri = $"otpauth://totp/StarBank:{login}?secret={Secret}&issuer=StarBank&digits=6&period=30" }
        });

    public Task<Authentification?> VerifierCodeAsync(string jetonDefi, string code, CancellationToken ct)
    {
        Codes.Add(code);
        Assert.Equal(JetonDefi, jetonDefi);
        if (Bloque)
            throw new ApiCoreException(HttpStatusCode.Forbidden, "L'API Core a répondu 403.",
                probleme: new ProblemeApi("Accès refusé", "Second facteur bloqué après 5 codes erronés : demandez à un administrateur de le réinitialiser.", new Dictionary<string, string>()));
        return Task.FromResult<Authentification?>(code != CodeJuste ? null : new Authentification
        {
            Jeton = "jeton-d-acces",
            Expiration = DateTime.UtcNow.AddHours(8),
            Employe = FakeAuthApi.Employes[0]
        });
    }
}

public class EnrolementConnexionTests
{
    private static UsineBackOffice Usine(AuthEnrolement auth)
    {
        var u = new UsineBackOffice();
        u.Remplacements.Add(s =>
        {
            s.AddSingleton<IAuthApi>(auth);
            s.AddSingleton<ISecondFacteurApi>(auth);
        });
        return u;
    }

    private static async Task<HttpResponseMessage> EtapeMotDePasseAsync(HttpClient client)
    {
        var jeton = await Formulaires.JetonAsync(client, "/Connexion");
        return await client.PostAsync("/Connexion", Formulaires.Champs(jeton,
            ("Identifiant", "conseiller.02"), ("MotDePasse", "peu-importe")));
    }

    private static async Task<HttpResponseMessage> EtapeCodeAsync(HttpClient client, string code)
    {
        var jeton = await Formulaires.JetonAsync(client, "/Connexion");
        return await client.PostAsync("/Connexion?handler=Code", Formulaires.Champs(jeton, ("Code", code)));
    }

    [Fact]
    public async Task L_etape_2_montre_le_qr_code_et_la_cle_au_premier_acces()
    {
        var auth = new AuthEnrolement();
        await using var u = Usine(auth);
        var client = u.Client();

        var etape1 = await EtapeMotDePasseAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, etape1.StatusCode);
        var reponse = await client.GetAsync("/Connexion");
        var brut = await reponse.Content.ReadAsStringAsync();
        var html = WebUtility.HtmlDecode(brut);

        Assert.Contains("Activer la double vérification", html);
        Assert.Contains("src=\"data:image/png;base64,", brut);
        Assert.Contains("JBSW Y3DP EHPK 3PXP", html); // clé groupée par 4
        Assert.DoesNotContain(AuthEnrolement.Secret, html); // jamais d'un seul bloc ni dans l'URI
        Assert.DoesNotContain("otpauth", html);
        Assert.Contains("name=\"Code\"", html);
        Assert.DoesNotContain(" style=\"", html);
        // La clé est à l'écran : aucun cache ne doit garder la page.
        Assert.Contains("no-store", reponse.Headers.CacheControl!.ToString());
        // Le jeton de défi reste côté serveur.
        Assert.DoesNotContain(AuthEnrolement.JetonDefi, html);
        Assert.DoesNotContain(AuthEnrolement.JetonDefi, string.Join("\n", etape1.Headers.GetValues("Set-Cookie")));
    }

    [Fact]
    public async Task Le_bon_code_apres_l_enrolement_ouvre_la_session()
    {
        var auth = new AuthEnrolement();
        await using var u = Usine(auth);
        var client = u.Client();
        await EtapeMotDePasseAsync(client);

        var reponse = await EtapeCodeAsync(client, "123 456");

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Contains(reponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-starbank="));
        Assert.Equal("123456", Assert.Single(auth.Codes));
    }

    [Fact]
    public async Task Un_code_faux_reste_sur_l_enrolement()
    {
        var auth = new AuthEnrolement();
        await using var u = Usine(auth);
        var client = u.Client();
        await EtapeMotDePasseAsync(client);

        var reponse = await EtapeCodeAsync(client, "000000");

        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains(ConnexionModel.MessageCodeRefuse, html);
        Assert.Contains("Activer la double vérification", html);
        Assert.DoesNotContain("__Host-starbank=", string.Join("\n", reponse.Headers.TryGetValues("Set-Cookie", out var c) ? c : []));
    }

    [Fact]
    public async Task Un_second_facteur_bloque_affiche_le_detail_de_l_api_et_recommence_au_mot_de_passe()
    {
        var auth = new AuthEnrolement { Bloque = true };
        await using var u = Usine(auth);
        var client = u.Client();
        await EtapeMotDePasseAsync(client);

        var reponse = await EtapeCodeAsync(client, "123456");

        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("Second facteur bloqué après 5 codes erronés : demandez à un administrateur de le réinitialiser.", html);
        Assert.Contains("name=\"MotDePasse\"", html);
        Assert.DoesNotContain("__Host-starbank=", string.Join("\n", reponse.Headers.TryGetValues("Set-Cookie", out var c) ? c : []));
    }

    [Fact]
    public async Task Le_mode_demo_passe_toujours_par_l_etape_code_sans_enrolement()
    {
        var opts = Microsoft.Extensions.Options.Options.Create(new DemoOptions { MotDePasse = "x-demo-1", CodeSecondFacteur = "246810" });
        var api = new FakeAuthApi(opts);

        var defi = await api.ConnexionAsync("conseiller.02", "x-demo-1", default);

        Assert.NotNull(defi);
        Assert.Equal(EtapesConnexion.Code, defi.Etape);
        Assert.Null(defi.Enrolement);
        Assert.Null(await api.VerifierCodeAsync(defi.Jeton, "000000", default));
        Assert.NotNull(await api.VerifierCodeAsync(defi.Jeton, "246810", default));
    }

    [Theory]
    [InlineData("JBSWY3DPEHPK3PXP", "JBSW Y3DP EHPK 3PXP")]
    [InlineData("jbswy3dpehpk3pxpab", "JBSW Y3DP EHPK 3PXP AB")]
    public void La_cle_est_groupee_par_quatre(string secret, string attendu) =>
        Assert.Equal(attendu, VueEnrolement.CleGroupee(secret));

    [Fact]
    public void Le_qr_code_est_une_image_png_en_data_uri() =>
        Assert.StartsWith("data:image/png;base64,iVBOR", VueEnrolement.QrCodeImage("otpauth://totp/StarBank:a?secret=JBSWY3DPEHPK3PXP"));
}

/// <summary>Client HTTP de l'API Core face à un faux serveur : formats XML des trois routes.</summary>
public class HttpAuthApiTests
{
    private sealed class Serveur(HttpStatusCode statut, string corps) : HttpMessageHandler
    {
        public HttpRequestMessage? Requete { get; private set; }
        public string? CorpsRecu { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            Requete = requete;
            CorpsRecu = requete.Content is null ? null : await requete.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(statut) { Content = new StringContent(corps, Encoding.UTF8, "application/xml") };
        }
    }

    private static HttpAuthApi Api(Serveur serveur) =>
        new(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") });

    private const string Employe = "<Employe><Id>6f1c2a4e-0000-4000-8000-000000000002</Id><Matricule>CNS-002</Matricule><Nom>A</Nom><Login>conseiller.02</Login><Role>Conseiller</Role><Actif>true</Actif><DoitChangerMotDePasse>false</DoitChangerMotDePasse></Employe>";

    [Fact]
    public async Task La_connexion_lit_le_defi_et_l_enrolement()
    {
        var serveur = new Serveur(HttpStatusCode.OK,
            $"<Defi><Jeton>abc</Jeton><Expiration>2026-12-18T10:00:00Z</Expiration><Etape>Enrolement</Etape>{Employe}" +
            "<Enrolement><Secret>JBSWY3DPEHPK3PXP</Secret><Uri>otpauth://totp/StarBank:c?secret=JBSWY3DPEHPK3PXP</Uri></Enrolement></Defi>");

        var defi = await Api(serveur).ConnexionAsync("conseiller.02", "mdp", default);

        Assert.NotNull(defi);
        Assert.Equal("abc", defi.Jeton);
        Assert.Equal(EtapesConnexion.Enrolement, defi.Etape);
        Assert.Equal("conseiller.02", defi.Employe.Login);
        Assert.Equal("JBSWY3DPEHPK3PXP", defi.Enrolement!.Secret);
        Assert.Equal("api/auth/connexion", serveur.Requete!.RequestUri!.AbsolutePath.TrimStart('/'));
        Assert.Contains("<Login>conseiller.02</Login>", serveur.CorpsRecu);
    }

    [Fact]
    public async Task La_connexion_sans_enrolement_n_a_pas_de_secret()
    {
        var serveur = new Serveur(HttpStatusCode.OK, $"<Defi><Jeton>abc</Jeton><Expiration>2026-12-18T10:00:00Z</Expiration><Etape>Code</Etape>{Employe}</Defi>");
        var defi = await Api(serveur).ConnexionAsync("conseiller.02", "mdp", default);
        Assert.Equal(EtapesConnexion.Code, defi!.Etape);
        Assert.Null(defi.Enrolement);
    }

    [Fact]
    public async Task Une_connexion_refusee_en_401_donne_null() =>
        Assert.Null(await Api(new Serveur(HttpStatusCode.Unauthorized, "")).ConnexionAsync("a", "b", default));

    [Fact]
    public async Task Le_second_facteur_envoie_defi_et_code_et_lit_le_jeton_complet()
    {
        var serveur = new Serveur(HttpStatusCode.OK,
            $"<Authentification><Jeton>complet</Jeton><TypeJeton>Bearer</TypeJeton><Expiration>2026-12-18T18:00:00Z</Expiration>{Employe}</Authentification>");

        var reponse = await Api(serveur).VerifierCodeAsync("defi-123", "654321", default);

        Assert.Equal("complet", reponse!.Jeton);
        Assert.Equal("/api/auth/second-facteur", serveur.Requete!.RequestUri!.AbsolutePath);
        Assert.Contains("<Defi>defi-123</Defi>", serveur.CorpsRecu);
        Assert.Contains("<Code>654321</Code>", serveur.CorpsRecu);
    }

    [Fact]
    public async Task Un_code_faux_en_401_donne_null() =>
        Assert.Null(await Api(new Serveur(HttpStatusCode.Unauthorized, "")).VerifierCodeAsync("d", "000000", default));

    [Fact]
    public async Task Le_blocage_en_403_remonte_le_detail_de_l_api()
    {
        var serveur = new Serveur(HttpStatusCode.Forbidden,
            "<problem xmlns=\"urn:ietf:rfc:7807\"><title>Accès refusé</title><status>403</status><detail>Second facteur bloqué après 5 codes erronés : demandez à un administrateur de le réinitialiser.</detail></problem>");

        var e = await Assert.ThrowsAsync<ApiCoreException>(() => Api(serveur).VerifierCodeAsync("d", "000000", default));

        Assert.True(e.EstRefusMetier);
        Assert.Contains("demandez à un administrateur", e.Probleme!.Detail);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task La_verification_du_mot_de_passe_lit_le_resultat(string valide, bool attendu)
    {
        var serveur = new Serveur(HttpStatusCode.OK, $"<ResultatVerification><Valide>{valide}</Valide></ResultatVerification>");

        var resultat = await Api(serveur).VerifierAsync(Guid.NewGuid(), "mdp", default);

        Assert.Equal(attendu, resultat);
        Assert.Equal("/api/auth/verification", serveur.Requete!.RequestUri!.AbsolutePath);
        Assert.Contains("<MotDePasse>mdp</MotDePasse>", serveur.CorpsRecu);
    }
}
