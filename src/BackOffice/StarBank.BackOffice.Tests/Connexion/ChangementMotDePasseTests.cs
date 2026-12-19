using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Connexion;

/// <summary>Espion du changement de mot de passe provisoire.</summary>
internal sealed class ChangementEspion : IChangementMotDePasseApi
{
    public ResultatChangementMotDePasse Resultat { get; set; } = ResultatChangementMotDePasse.Change;
    public ApiCoreException? Echec { get; set; }
    public List<(string Jeton, string Ancien, string Nouveau)> Appels { get; } = [];
    public List<string> Fermetures { get; } = [];

    public Task<ResultatChangementMotDePasse> ChangerAsync(string jeton, string ancien, string nouveau, CancellationToken ct)
    {
        Appels.Add((jeton, ancien, nouveau));
        if (Echec is not null) throw Echec;
        return Task.FromResult(Resultat);
    }

    public Task FermerSessionAsync(string jeton, CancellationToken ct)
    {
        Fermetures.Add(jeton);
        return Task.CompletedTask;
    }
}

public class PolitiqueMotDePasseTests
{
    private const string Bon = "un-bon-mot-de-passe-9";

    [Fact]
    public void Un_changement_conforme_ne_donne_aucune_erreur() =>
        Assert.Empty(PolitiqueMotDePasse.Verifier("ancien", Bon, Bon));

    [Fact]
    public void Moins_de_douze_caracteres_est_refuse() =>
        Assert.Contains(PolitiqueMotDePasse.Verifier("ancien", "court-12345", "court-12345"), e => e.Contains("au moins 12 caractères"));

    [Fact]
    public void Plus_de_cent_vingt_huit_caracteres_est_refuse()
    {
        var long_ = new string('a', 129);
        Assert.Contains(PolitiqueMotDePasse.Verifier("ancien", long_, long_), e => e.Contains("128"));
    }

    [Fact]
    public void Le_nouveau_doit_differer_de_l_ancien() =>
        Assert.Contains(PolitiqueMotDePasse.Verifier(Bon, Bon, Bon), e => e.Contains("différent de l'ancien"));

    [Fact]
    public void La_confirmation_doit_correspondre() =>
        Assert.Contains(PolitiqueMotDePasse.Verifier("ancien", Bon, Bon + "x"), e => e.Contains("confirmation"));

    [Fact]
    public void Les_champs_vides_sont_signales()
    {
        var erreurs = PolitiqueMotDePasse.Verifier(null, "", null);
        Assert.Contains(erreurs, e => e.Contains("mot de passe actuel"));
        Assert.Contains(erreurs, e => e.Contains("nouveau mot de passe"));
    }

    [Fact]
    public void Un_mot_de_passe_fait_d_espaces_est_absent_comme_pour_l_api()
    {
        var espaces = new string(' ', 14);
        var erreurs = PolitiqueMotDePasse.Verifier("ancien", espaces, espaces);
        Assert.Contains(erreurs, e => e.Contains("Saisissez le nouveau mot de passe"));
    }
}

public class ChangementMotDePasseIntegrationTests
{
    private const string Ancien = UsineBackOffice.MotDePasseDemo;
    private const string Nouveau = "un-nouveau-mot-de-passe-9";

    private static UsineBackOffice Usine(ChangementEspion espion)
    {
        var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IChangementMotDePasseApi>(espion));
        return u;
    }

    private static string Cookies(HttpResponseMessage r) =>
        string.Join("\n", r.Headers.TryGetValues("Set-Cookie", out var c) ? c : []);

    /// <summary>Mot de passe puis code d'un employé provisoire (conseiller.09) ; rend la réponse de l'étape code.</summary>
    private static async Task<HttpResponseMessage> ConnecterProvisoireAsync(HttpClient client)
    {
        var jeton = await Formulaires.JetonAsync(client, "/Connexion");
        await client.PostAsync("/Connexion", Formulaires.Champs(jeton, ("Identifiant", "conseiller.09"), ("MotDePasse", Ancien)));
        jeton = await Formulaires.JetonAsync(client, "/Connexion");
        return await client.PostAsync("/Connexion?handler=Code", Formulaires.Champs(jeton, ("Code", UsineBackOffice.CodeDemo)));
    }

    private static async Task<HttpResponseMessage> ChangerAsync(HttpClient client, string ancien, string nouveau, string confirmation)
    {
        var jeton = await Formulaires.JetonAsync(client, "/ChangerMotDePasse");
        return await client.PostAsync("/ChangerMotDePasse", Formulaires.Champs(jeton,
            ("AncienMotDePasse", ancien), ("NouveauMotDePasse", nouveau), ("Confirmation", confirmation)));
    }

    private static async Task<string> HtmlAsync(HttpResponseMessage r) => WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

    [Fact]
    public async Task Un_employe_provisoire_est_envoye_vers_l_ecran_sans_session_de_back_office()
    {
        await using var u = Usine(new ChangementEspion());
        var client = u.Client();

        var reponse = await ConnecterProvisoireAsync(client);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/ChangerMotDePasse", reponse.Headers.Location!.OriginalString);
        Assert.DoesNotContain("__Host-starbank=", Cookies(reponse));
        var attente = Assert.Single(reponse.Headers.GetValues("Set-Cookie"), c => c.StartsWith(ChangementsMotDePasseEnAttente.Cookie + "="));
        Assert.Contains("httponly", attente, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", attente, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("jeton-factice", attente); // le jeton provisoire reste côté serveur

        var page = await client.GetAsync("/ChangerMotDePasse");
        var html = await HtmlAsync(page);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Changer votre mot de passe", html);
        Assert.Contains("Entre 12 et 128 caractères.", html);
        Assert.Contains("Différent du mot de passe actuel.", html);
        Assert.Contains("name=\"AncienMotDePasse\"", html);
        Assert.Contains("name=\"NouveauMotDePasse\"", html);
        Assert.Contains("name=\"Confirmation\"", html);
        Assert.Contains("no-store", page.Headers.CacheControl!.ToString());
        Assert.DoesNotContain(" style=\"", html);
        Assert.DoesNotContain("jeton-factice", html);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/AVenir")]
    [InlineData("/Conseil/Clients")]
    [InlineData("/Administration/Journal")]
    [InlineData("/RH/Employes")]
    public async Task Pendant_l_etat_provisoire_aucune_autre_page_ne_s_ouvre(string chemin)
    {
        await using var u = Usine(new ChangementEspion());
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var reponse = await client.GetAsync(chemin);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Contains("/Connexion", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task L_ecran_sans_attente_renvoie_a_la_connexion()
    {
        await using var u = Usine(new ChangementEspion());
        var client = u.Client();

        var reponse = await client.GetAsync("/ChangerMotDePasse");

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Contains("motif=" + ConnexionModel.MotifChangementExpire, reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Un_changement_reussi_ferme_la_session_provisoire_et_demande_de_se_reconnecter()
    {
        var espion = new ChangementEspion();
        await using var u = Usine(espion);
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var reponse = await ChangerAsync(client, Ancien, Nouveau, Nouveau);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Contains("motif=" + ConnexionModel.MotifMotDePasseChange, reponse.Headers.Location!.OriginalString);
        var appel = Assert.Single(espion.Appels);
        Assert.StartsWith("jeton-factice-provisoire-", appel.Jeton);
        Assert.Equal((Ancien, Nouveau), (appel.Ancien, appel.Nouveau));
        Assert.Empty(espion.Fermetures); // l'API a déjà fermé toutes les sessions au changement
        Assert.DoesNotContain("__Host-starbank=", Cookies(reponse)); // pas de session ouverte
        Assert.Contains(ChangementsMotDePasseEnAttente.Cookie + "=;", Cookies(reponse));

        var connexion = await HtmlAsync(await client.GetAsync("/Connexion?motif=" + ConnexionModel.MotifMotDePasseChange));
        Assert.Contains(ConnexionModel.MessageMotDePasseChange, connexion);
        Assert.Contains("name=\"MotDePasse\"", connexion);
        // L'attente est terminée : l'écran n'est plus accessible.
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ChangerMotDePasse")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);
    }

    [Theory]
    [InlineData("court-12", "court-12", "au moins 12 caractères")]
    [InlineData("un-nouveau-mot-de-passe-9", "autre-chose-mot-de-passe", "La confirmation ne correspond pas")]
    [InlineData(Ancien, Ancien, "différent de l'ancien")]
    public async Task Les_regles_sont_verifiees_avant_l_envoi_a_l_api(string nouveau, string confirmation, string attendu)
    {
        var espion = new ChangementEspion();
        await using var u = Usine(espion);
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var reponse = await ChangerAsync(client, Ancien, nouveau, confirmation);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = await HtmlAsync(reponse);
        Assert.Contains(attendu, html);
        Assert.DoesNotContain(nouveau, html.Replace("Changer", "")); // jamais réaffiché
        Assert.Empty(espion.Appels);
        Assert.Empty(espion.Fermetures);
    }

    [Fact]
    public async Task Un_ancien_mot_de_passe_faux_est_signale_puis_la_session_est_abandonnee_apres_cinq_essais()
    {
        var espion = new ChangementEspion { Resultat = ResultatChangementMotDePasse.AncienIncorrect };
        await using var u = Usine(espion);
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var premiere = await ChangerAsync(client, "faux-faux-faux", Nouveau, Nouveau);
        Assert.Equal(HttpStatusCode.OK, premiere.StatusCode);
        Assert.Contains(ChangerMotDePasseModel.MessageAncienIncorrect, await HtmlAsync(premiere));

        HttpResponseMessage derniere = premiere;
        for (var i = 1; i < ChangementsMotDePasseEnAttente.EssaisMax; i++)
            derniere = await ChangerAsync(client, "faux-faux-faux", Nouveau, Nouveau);

        Assert.Equal(HttpStatusCode.Redirect, derniere.StatusCode);
        Assert.Contains("motif=" + ConnexionModel.MotifChangementExpire, derniere.Headers.Location!.OriginalString);
        Assert.Single(espion.Fermetures);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ChangerMotDePasse")).StatusCode);
    }

    [Fact]
    public async Task Un_jeton_provisoire_refuse_par_l_api_renvoie_a_la_connexion()
    {
        var espion = new ChangementEspion { Resultat = ResultatChangementMotDePasse.SessionExpiree };
        await using var u = Usine(espion);
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var reponse = await ChangerAsync(client, Ancien, Nouveau, Nouveau);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Contains("motif=" + ConnexionModel.MotifChangementExpire, reponse.Headers.Location!.OriginalString);
        var connexion = await HtmlAsync(await client.GetAsync(reponse.Headers.Location.OriginalString));
        Assert.Contains(ConnexionModel.MessageExpire, connexion);
    }

    [Fact]
    public async Task Le_refus_metier_de_l_api_est_affiche_avec_son_detail()
    {
        var espion = new ChangementEspion
        {
            Echec = new ApiCoreException(HttpStatusCode.UnprocessableEntity, "L'API Core a répondu 422.",
                probleme: new ProblemeApi("Règle métier non respectée", "Le nouveau mot de passe est trop courant.", new Dictionary<string, string>()))
        };
        await using var u = Usine(espion);
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var reponse = await ChangerAsync(client, Ancien, Nouveau, Nouveau);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("Le nouveau mot de passe est trop courant.", await HtmlAsync(reponse));
        Assert.Empty(espion.Fermetures); // l'employé peut réessayer
    }

    [Fact]
    public async Task Une_api_indisponible_donne_un_message_propre()
    {
        var espion = new ChangementEspion { Echec = new ApiCoreException(null, "L'API Core est injoignable.") };
        await using var u = Usine(espion);
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var reponse = await ChangerAsync(client, Ancien, Nouveau, Nouveau);

        Assert.Contains(ConnexionModel.MessageIndisponible, await HtmlAsync(reponse));
        Assert.DoesNotContain("injoignable", await HtmlAsync(reponse));
    }

    [Fact]
    public async Task Annuler_ferme_la_session_provisoire_et_revient_a_la_connexion()
    {
        var espion = new ChangementEspion();
        await using var u = Usine(espion);
        var client = u.Client();
        await ConnecterProvisoireAsync(client);
        var jeton = await Formulaires.JetonAsync(client, "/ChangerMotDePasse");

        var reponse = await client.PostAsync("/ChangerMotDePasse?handler=Annuler", Formulaires.Champs(jeton));

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/Connexion", reponse.Headers.Location!.OriginalString);
        Assert.Single(espion.Fermetures);
        Assert.Empty(espion.Appels);
    }

    [Fact]
    public async Task Le_formulaire_exige_le_jeton_antiforgery()
    {
        await using var u = Usine(new ChangementEspion());
        var client = u.Client();
        await ConnecterProvisoireAsync(client);

        var reponse = await client.PostAsync("/ChangerMotDePasse", new FormUrlEncodedContent(
            [new("AncienMotDePasse", Ancien), new("NouveauMotDePasse", Nouveau), new("Confirmation", Nouveau)]));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Le_mode_demo_accepte_le_bon_mot_de_passe_actuel_et_refuse_le_mauvais()
    {
        var api = new FakeAuthApi(Microsoft.Extensions.Options.Options.Create(new DemoOptions { MotDePasse = "x-demo-1", CodeSecondFacteur = "246810" }));
        var defi = await api.ConnexionAsync("conseiller.09", "x-demo-1", default);
        var auth = await api.VerifierCodeAsync(defi!.Jeton, "246810", default);

        Assert.True(auth!.Employe.DoitChangerMotDePasse);
        Assert.Equal(ResultatChangementMotDePasse.AncienIncorrect, await api.ChangerAsync(auth.Jeton, "autre", Nouveau, default));
        Assert.Equal(ResultatChangementMotDePasse.Change, await api.ChangerAsync(auth.Jeton, "x-demo-1", Nouveau, default));
        Assert.Equal(ResultatChangementMotDePasse.SessionExpiree, await api.ChangerAsync("jeton-inconnu", "x-demo-1", Nouveau, default));
    }
}

public class HttpChangementMotDePasseTests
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

    [Fact]
    public async Task Le_changement_envoie_le_jeton_provisoire_et_les_deux_mots_de_passe()
    {
        var serveur = new Serveur(HttpStatusCode.NoContent, "");

        var resultat = await Api(serveur).ChangerAsync("jeton-provisoire", "ancien", "nouveau-12345678", default);

        Assert.Equal(ResultatChangementMotDePasse.Change, resultat);
        Assert.Equal("/api/auth/mot-de-passe", serveur.Requete!.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer jeton-provisoire", serveur.Requete.Headers.Authorization!.ToString());
        Assert.Contains("<AncienMotDePasse>ancien</AncienMotDePasse>", serveur.CorpsRecu);
        Assert.Contains("<NouveauMotDePasse>nouveau-12345678</NouveauMotDePasse>", serveur.CorpsRecu);
    }

    [Fact]
    public async Task Un_401_detaille_est_un_ancien_mot_de_passe_faux() =>
        Assert.Equal(ResultatChangementMotDePasse.AncienIncorrect, await Api(new Serveur(HttpStatusCode.Unauthorized,
            "<problem xmlns=\"urn:ietf:rfc:7807\"><title>Authentification refusée</title><status>401</status><detail>Login ou mot de passe incorrect.</detail></problem>"))
            .ChangerAsync("j", "a", "n", default));

    [Fact]
    public async Task Un_401_sans_detail_est_un_jeton_refuse() =>
        Assert.Equal(ResultatChangementMotDePasse.SessionExpiree, await Api(new Serveur(HttpStatusCode.Unauthorized, ""))
            .ChangerAsync("j", "a", "n", default));

    [Fact]
    public async Task Un_422_remonte_le_detail_de_l_api()
    {
        var serveur = new Serveur(HttpStatusCode.UnprocessableEntity,
            "<problem xmlns=\"urn:ietf:rfc:7807\"><title>Règle métier non respectée</title><status>422</status><detail>Le nouveau mot de passe doit être différent de l'ancien.</detail></problem>");

        var e = await Assert.ThrowsAsync<ApiCoreException>(() => Api(serveur).ChangerAsync("j", "a", "n", default));

        Assert.Contains("différent de l'ancien", e.Probleme!.Detail);
    }

    [Fact]
    public async Task La_fermeture_envoie_le_jeton_provisoire_et_tolere_une_session_deja_fermee()
    {
        var serveur = new Serveur(HttpStatusCode.NoContent, "");
        await Api(serveur).FermerSessionAsync("jeton-provisoire", default);
        Assert.Equal("/api/auth/deconnexion", serveur.Requete!.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer jeton-provisoire", serveur.Requete.Headers.Authorization!.ToString());

        await Api(new Serveur(HttpStatusCode.Unauthorized, "")).FermerSessionAsync("j", default);
    }
}
