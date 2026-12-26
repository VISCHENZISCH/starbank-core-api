using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StarBank.Portail.Demo;
using StarBank.Portail.Donnees;
using StarBank.Portail.Identite;

namespace StarBank.Portail.Tests;

public class PortailTests
{
    private static Task<HttpResponseMessage> Activer(HttpClient c, string client = DonneesDemo.Client, string code = DonneesDemo.Code, string motDePasse = UsinePortail.MotDePasse) =>
        c.PostAsJsonAsync("/bff/activation", new { numeroClient = client, code, motDePasse });

    private static Task<HttpResponseMessage> Connecter(HttpClient c, string client = DonneesDemo.Client, string motDePasse = UsinePortail.MotDePasse) =>
        c.PostAsJsonAsync("/bff/connexion", new { numeroClient = client, motDePasse });

    private static Task<HttpResponseMessage> Code(HttpClient c, string code) => c.PostAsJsonAsync("/bff/second-facteur", new { code });

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task Refuse(HttpResponseMessage r, HttpStatusCode statut, string code)
    {
        Assert.Equal(statut, r.StatusCode);
        Assert.Equal(code, (await Json(r)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Un_client_s_active_puis_consulte_ses_comptes()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        Assert.Equal(JsonValueKind.Null, (await c.GetFromJsonAsync<JsonElement>("/bff/session")).GetProperty("etape").ValueKind);

        var r = await Activer(c);
        Assert.Equal("Enrolement", (await Json(r)).GetProperty("etape").GetString());
        var cookie = Assert.Single(r.Headers.GetValues("Set-Cookie"));
        foreach (var attribut in new[] { "__Host-", "secure", "httponly", "samesite=strict", "path=/" }) Assert.Contains(attribut, cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/bff/comptes")).StatusCode); // pas avant le second facteur

        var installation = await Json(await c.PostAsync("/bff/second-facteur/installation", null));
        Assert.StartsWith("data:image/svg+xml;base64,", installation.GetProperty("imageQr").GetString());
        Assert.Equal("Ouverte", (await Json(await Code(c, UsinePortail.Totp(installation.GetProperty("cle").GetString()!)))).GetProperty("etape").GetString());

        var session = await c.GetFromJsonAsync<JsonElement>("/bff/session");
        Assert.Equal("Madame", session.GetProperty("civilite").GetString());
        Assert.Equal("Awa", session.GetProperty("prenom").GetString());
        var reponse = await c.GetAsync("/bff/comptes");
        Assert.Equal("no-store", reponse.Headers.CacheControl!.ToString());
        var comptes = (await Json(reponse)).EnumerateArray().ToList();
        Assert.Equal(["CPT-0102", "CPT-0103"], comptes.Select(x => x.GetProperty("numero").GetString()));
        Assert.Equal(3_460_000m, comptes[0].GetProperty("solde").GetDecimal());

        var url = $"/bff/comptes/{comptes[0].GetProperty("id").GetGuid()}/operations";
        var page1 = await c.GetFromJsonAsync<JsonElement>(url);
        var page2 = await c.GetFromJsonAsync<JsonElement>(url + "?page=2");
        Assert.Equal((26, 20, 6), (page1.GetProperty("total").GetInt32(), page1.GetProperty("operations").GetArrayLength(), page2.GetProperty("operations").GetArrayLength()));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync(url + "?page=0")).StatusCode);
    }

    [Fact]
    public async Task Un_client_ne_voit_jamais_le_compte_d_un_autre()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        await u.ActiverAsync(c);
        Guid autre = default;
        await u.DansLaBaseAsync(async (db, _) => autre = (await db.Comptes.SingleAsync(x => x.Numero == "CPT-0200")).Id);
        await Refuse(await c.GetAsync($"/bff/comptes/{autre}/operations"), HttpStatusCode.NotFound, "Introuvable");
        await Refuse(await c.GetAsync($"/bff/comptes/{Guid.NewGuid()}/operations"), HttpStatusCode.NotFound, "Introuvable");
    }

    [Fact]
    public async Task Sans_session_rien_n_est_lisible_et_sans_en_tete_rien_n_est_accepte()
    {
        await using var u = new UsinePortail();
        Assert.Equal(HttpStatusCode.Unauthorized, (await u.Navigateur().GetAsync("/bff/comptes")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await u.Navigateur().PostAsync("/bff/second-facteur/installation", null)).StatusCode);
        await Refuse(await Activer(u.Navigateur(enTete: false)), HttpStatusCode.Forbidden, "OrigineRefusee");
        Assert.Equal(HttpStatusCode.OK, (await u.Navigateur().GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Apres_cinq_mauvais_codes_le_bon_est_refuse()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        for (var i = 0; i < 5; i++) await Refuse(await Activer(c, code: "00000" + i), HttpStatusCode.BadRequest, "ActivationRefusee");
        await Refuse(await Activer(c), HttpStatusCode.BadRequest, "ActivationRefusee");
    }

    [Fact]
    public async Task Des_essais_simultanes_ne_donnent_pas_plus_de_chances()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Activer(c, code: $"0000{i:D2}")));
        await u.DansLaBaseAsync(async (db, _) => Assert.InRange((await db.EssaisActivation.SingleAsync()).Essais, 1, 5));
    }

    [Fact]
    public async Task Le_code_d_activation_expire_et_ne_sert_qu_une_fois()
    {
        await using var u = new UsinePortail();
        await u.ActiverAsync(u.Navigateur());
        await Refuse(await Activer(u.Navigateur(), motDePasse: "un autre mot de passe"), HttpStatusCode.BadRequest, "ActivationRefusee");
        u.Horloge.Avancer(TimeSpan.FromHours(25));
        await Refuse(await Activer(u.Navigateur(), DonneesDemo.AutreClient), HttpStatusCode.BadRequest, "ActivationRefusee");
    }

    [Fact]
    public async Task Un_nouveau_code_remplace_le_mot_de_passe_et_ferme_les_sessions()
    {
        await using var u = new UsinePortail();
        var ancien = u.Navigateur();
        var ancienneCle = await u.ActiverAsync(ancien);
        await u.DansLaBaseAsync(async (db, s) =>
        {
            var client = await db.Clients.SingleAsync(x => x.NumeroClient == DonneesDemo.Client);
            client.CodeEmpreinte = s.GetRequiredService<EmpreinteCode>().Calculer(client.Id, "135791");
        });

        var c = u.Navigateur();
        Assert.Equal("Enrolement", (await Json(await Activer(c, code: "135791", motDePasse: "nouvelle phrase secrète"))).GetProperty("etape").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await ancien.GetAsync("/bff/comptes")).StatusCode);
        await Refuse(await Connecter(u.Navigateur()), HttpStatusCode.BadRequest, "ConnexionRefusee");
        await Refuse(await Code(c, UsinePortail.Totp(ancienneCle, 1)), HttpStatusCode.BadRequest, "CodeRefuse"); // ancienne application oubliée
    }

    [Fact]
    public async Task La_connexion_demande_un_code_qui_ne_sert_pas_deux_fois()
    {
        await using var u = new UsinePortail();
        var cle = await u.ActiverAsync(u.Navigateur());
        string dernier = "";
        await u.DansLaBaseAsync(async (db, _) => dernier = (await db.Users.SingleAsync()).DernierCode!);

        var c = u.Navigateur();
        Assert.Equal("SecondFacteur", (await Json(await Connecter(c))).GetProperty("etape").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/bff/comptes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/bff/second-facteur/installation", null)).StatusCode); // déjà installée : le secret ne ressort pas
        await Refuse(await Code(c, dernier), HttpStatusCode.BadRequest, "CodeRefuse");
        Assert.Equal(HttpStatusCode.OK, (await Code(c, UsinePortail.Totp(cle, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/bff/comptes")).StatusCode);
    }

    [Fact]
    public async Task Cinq_mauvais_mots_de_passe_bloquent_et_un_client_inconnu_recoit_la_meme_reponse()
    {
        await using var u = new UsinePortail();
        await u.ActiverAsync(u.Navigateur());
        var c = u.Navigateur();
        var inconnu = await (await Connecter(c, "CLI-999999")).Content.ReadFromJsonAsync<JsonElement>();
        for (var i = 0; i < 5; i++)
        {
            var refus = await Json(await Connecter(c, motDePasse: "mauvais mot de passe"));
            Assert.Equal(inconnu.GetProperty("detail").GetString(), refus.GetProperty("detail").GetString());
        }
        await Refuse(await Connecter(c), HttpStatusCode.BadRequest, "ConnexionRefusee");
    }

    [Fact]
    public async Task Quatre_erreurs_puis_le_bon_mot_de_passe_laissent_saisir_le_code()
    {
        await using var u = new UsinePortail();
        var cle = await u.ActiverAsync(u.Navigateur());
        var c = u.Navigateur();
        for (var i = 0; i < 4; i++) await Connecter(c, motDePasse: "mauvais mot de passe");
        Assert.Equal(HttpStatusCode.OK, (await Connecter(c)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Code(c, UsinePortail.Totp(cle, 1))).StatusCode);
    }

    [Fact]
    public async Task Un_acces_gele_ferme_la_session_et_refuse_la_connexion()
    {
        await using var u = new UsinePortail();
        await Refuse(await Activer(u.Navigateur(), DonneesDemo.ClientGele), HttpStatusCode.BadRequest, "ActivationRefusee");
        var c = u.Navigateur();
        await u.ActiverAsync(c);
        await u.DansLaBaseAsync(async (db, _) => (await db.Clients.SingleAsync(x => x.NumeroClient == DonneesDemo.Client)).Acces = EtatAcces.Gele);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/bff/comptes")).StatusCode);
        await Refuse(await Connecter(c), HttpStatusCode.Forbidden, "AccesGele");
    }

    [Fact]
    public async Task La_session_se_ferme_seule_et_un_cookie_copie_ne_survit_pas_a_la_deconnexion()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        var cle = await u.ActiverAsync(c);
        u.Horloge.Avancer(TimeSpan.FromMinutes(4));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/bff/comptes")).StatusCode); // l'activité prolonge la session
        u.Horloge.Avancer(TimeSpan.FromMinutes(4));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/bff/comptes")).StatusCode);
        u.Horloge.Avancer(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/bff/comptes")).StatusCode);

        await Connecter(c);
        var cookie = (await Code(c, UsinePortail.Totp(cle, 1))).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        var copie = u.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        copie.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await copie.GetAsync("/bff/comptes")).StatusCode);
        await c.PostAsync("/bff/deconnexion", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await copie.GetAsync("/bff/comptes")).StatusCode);
    }

    [Fact]
    public async Task Un_mot_de_passe_faible_est_explique_sans_consommer_d_essai()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        var r = await Activer(c, motDePasse: "court");
        Assert.Contains("au moins 12 caractères", (await Json(r)).GetProperty("detail").GetString());
        await u.DansLaBaseAsync(async (db, _) => Assert.Empty(await db.EssaisActivation.ToListAsync()));
        await Refuse(await Activer(c, code: ""), HttpStatusCode.BadRequest, "SaisieInvalide");
    }

    [Fact]
    public async Task La_base_ne_garde_ni_secret_ni_jeton_en_clair()
    {
        await using var u = new UsinePortail();
        var cle = await u.ActiverAsync(u.Navigateur());
        await u.DansLaBaseAsync(async (db, _) =>
        {
            Assert.DoesNotContain(cle, (await db.UserTokens.SingleAsync()).Value);
            Assert.Equal(64, (await db.Sessions.SingleAsync()).Empreinte.Length);
            Assert.DoesNotContain(UsinePortail.MotDePasse, (await db.Users.SingleAsync()).PasswordHash);
        });
    }

    private static object Demande(Guid cle, string pays = "bj", string naissance = "1998-05-14", string courriel = "koffi@exemple.bj", bool donnees = true, string? civilite = "Monsieur") => new
    {
        cle, pays, civilite, prenom = "Koffi", nom = "Dossou", dateNaissance = naissance, courriel, telephone = "+229 01 97 00 00 00",
        ville = "Cotonou", accepteConditions = true, accepteDonnees = donnees, certifieExact = true
    };

    [Fact]
    public async Task Une_demande_deposee_est_enregistree_une_seule_fois()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        var cle = Guid.NewGuid();
        var recue = await Json(await c.PostAsJsonAsync("/bff/demandes", Demande(cle)));
        var encore = await Json(await c.PostAsJsonAsync("/bff/demandes", Demande(cle)));
        Assert.Equal(recue.GetProperty("reference").GetString(), encore.GetProperty("reference").GetString());
        await u.DansLaBaseAsync(async (db, _) => Assert.Equal("2290197000000", (await db.Demandes.SingleAsync()).Telephone));
    }

    [Fact]
    public async Task Une_demande_d_ouverture_mene_jusqu_au_compte()
    {
        await using var u = new UsinePortail { EnMemoire = true };
        var c = u.Navigateur();
        var cle = Guid.NewGuid();
        var recue = await Json(await c.PostAsJsonAsync("/bff/demandes", Demande(cle)));
        var encore = await Json(await c.PostAsJsonAsync("/bff/demandes", Demande(cle)));
        Assert.Equal(recue.GetProperty("reference").GetString(), encore.GetProperty("reference").GetString());
        Assert.Equal(JsonValueKind.Null, encore.GetProperty("demonstration").ValueKind); // les identifiants ne ressortent pas
        await u.DansLaBaseAsync(async (db, _) => Assert.Equal("2290197000000", (await db.Demandes.SingleAsync()).Telephone));

        var acces = recue.GetProperty("demonstration");
        await u.DansLaBaseAsync(async (db, _) =>
        {
            var numero = acces.GetProperty("numeroClient").GetString();
            Assert.Equal(Civilite.Monsieur, (await db.Clients.SingleAsync(x => x.NumeroClient == numero)).Civilite);
        });
        var r = await Activer(c, acces.GetProperty("numeroClient").GetString()!, acces.GetProperty("code").GetString()!);
        Assert.Equal("Enrolement", (await Json(r)).GetProperty("etape").GetString());
    }

    [Fact]
    public async Task Une_demande_incomplete_dit_quel_champ_corriger()
    {
        await using var u = new UsinePortail();
        var c = u.Navigateur();
        async Task Erreur(object demande, string champ)
        {
            var r = await c.PostAsJsonAsync("/bff/demandes", demande);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(champ, Assert.Single((await Json(r)).GetProperty("champs").EnumerateObject()).Name);
        }
        await Erreur(Demande(Guid.NewGuid(), pays: "tg"), "pays");
        await Erreur(Demande(Guid.NewGuid(), civilite: null), "civilite");
        await Erreur(Demande(Guid.NewGuid(), civilite: "1"), "civilite");
        await Erreur(Demande(Guid.NewGuid(), naissance: DateTime.UtcNow.AddYears(-17).ToString("yyyy-MM-dd")), "dateNaissance");
        await Erreur(Demande(Guid.NewGuid(), courriel: "koffi@exemple"), "courriel");
        await Erreur(Demande(Guid.NewGuid(), donnees: false), "accords");
        await u.DansLaBaseAsync(async (db, _) => Assert.Empty(await db.Demandes.ToListAsync()));
    }

    [Fact]
    public async Task Sans_https_seule_la_demonstration_accepte_un_cookie_simple()
    {
        await using var u = new UsinePortail { EnMemoire = true };
        var c = u.CreateClient(new() { BaseAddress = new Uri("http://localhost") });
        c.DefaultRequestHeaders.Add("X-StarBank-Portail", "1");
        await u.ActiverAsync(c);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/bff/comptes")).StatusCode);
    }

    [Fact]
    public async Task Trop_d_essais_par_minute_sont_refuses()
    {
        await using var u = new UsinePortail { Configuration = { ["Portail:EssaisParMinute"] = "2" } };
        var c = u.Navigateur();
        await Connecter(c);
        await Connecter(c);
        await Refuse(await Connecter(c), HttpStatusCode.TooManyRequests, "TropDEssais");
    }

    /// <summary>Compare le modèle à la dernière migration, sans se connecter à une base.</summary>
    [Fact]
    public void Le_modele_n_a_pas_de_changement_sans_migration()
    {
        using var db = new FabriqueMigrations().CreateDbContext([]);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Theory]
    [InlineData("Production", "true", "interdit en production")]
    [InlineData("Production", "false", "ConnectionStrings:Portail est obligatoire")]
    public void Un_mauvais_reglage_empeche_le_demarrage(string environnement, string demo, string message)
    {
        using var u = new UsinePortail { EnMemoire = true, Environnement = environnement, Configuration = { ["Portail:Demo"] = demo } };
        Assert.Contains(message, Assert.Throws<OptionsValidationException>(() => u.CreateClient()).Message);
    }
}
