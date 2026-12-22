using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Persistence;
using StarBank.Infrastructure.Securite;

namespace StarBank.Api.Tests.Auth;

public class SecondFacteurTests
{
    private static async Task<XElement> ConnexionAsync(UsineApi usine, string login, string motDePasse = UsineApi.MotDePasse)
    {
        var r = await usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml($"<Connexion><Login>{login}</Login><MotDePasse>{motDePasse}</MotDePasse></Connexion>"));
        r.EnsureSuccessStatusCode();
        return await UsineApi.LireXmlAsync(r);
    }

    private static Task<HttpResponseMessage> SecondFacteurAsync(UsineApi usine, string defi, string code) =>
        usine.ClientXml().PostAsync("api/auth/second-facteur",
            UsineApi.Xml($"<SecondFacteur><Defi>{defi}</Defi><Code>{code}</Code></SecondFacteur>"));

    /// <summary>Connexion + enrôlement confirmé : l'employé a ensuite un second facteur actif.</summary>
    private static async Task<UsineApi> UsineAvecEmployeEnroleAsync(string login = "rh.01")
    {
        var usine = new UsineApi();
        await usine.AjouterEmployeAsync(login, Role.RH);
        await usine.ConnexionCompleteAsync(login);
        return usine;
    }

    [Fact]
    public async Task Connexion_renvoie_un_defi_sans_jeton_d_acces_et_propose_l_enrolement()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);

        var defi = await ConnexionAsync(usine, "rh.01");

        Assert.Equal("Defi", defi.Name.LocalName);
        Assert.Equal("Enrolement", UsineApi.Valeur(defi, "Etape"));
        Assert.False(string.IsNullOrEmpty(UsineApi.Valeur(defi, "Jeton")));
        Assert.Equal("rh.01", UsineApi.Valeur(defi, "Login"));
        Assert.Null(defi.Descendants().FirstOrDefault(e => e.Name.LocalName == "TypeJeton"));
        var uri = UsineApi.Valeur(defi, "Uri")!;
        Assert.StartsWith("otpauth://totp/StarBank:rh.01?secret=", uri);
        Assert.Contains("&issuer=StarBank&digits=6&period=30", uri);
        Assert.Contains(UsineApi.Valeur(defi, "Secret")!, uri);
    }

    [Fact]
    public async Task Le_jeton_de_defi_est_refuse_comme_jeton_d_acces()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;

        var r = await usine.ClientXml(defi).GetAsync("api/auth/moi");

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Enrolement_puis_code_donne_un_jeton_complet_et_active_le_second_facteur()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var defi = await ConnexionAsync(usine, "rh.01");
        var secret = Totp.DepuisBase32(UsineApi.Valeur(defi, "Secret")!);
        var code = Totp.Code(secret, Totp.Pas(usine.Horloge.GetUtcNow()));

        var r = await SecondFacteurAsync(usine, UsineApi.Valeur(defi, "Jeton")!, code);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var jeton = UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "Jeton")!;
        var moi = await usine.ClientXml(jeton).GetAsync("api/auth/moi");
        Assert.Equal(HttpStatusCode.OK, moi.StatusCode);

        var employe = await usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync());
        Assert.True(employe.SecondFacteurActif);
        Assert.Equal(0, employe.EchecsSecondFacteur);
        Assert.NotNull(employe.DerniereConnexion);
        Assert.NotNull(employe.SecondFacteurDernierPas);

        // Connexions suivantes : étape Code, sans nouvel enrôlement.
        var suivante = await ConnexionAsync(usine, "rh.01");
        Assert.Equal("Code", UsineApi.Valeur(suivante, "Etape"));
        Assert.Null(suivante.Descendants().FirstOrDefault(e => e.Name.LocalName == "Enrolement"));
    }

    [Fact]
    public async Task Le_secret_n_est_jamais_stocke_en_clair()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var defi = await ConnexionAsync(usine, "rh.01");
        var secret = Totp.DepuisBase32(UsineApi.Valeur(defi, "Secret")!);

        var stocke = (await usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync())).SecondFacteurSecret!;

        Assert.Equal(12 + 16 + 20, stocke.Length);
        Assert.False(stocke.AsSpan().IndexOf(secret) >= 0);
        Assert.DoesNotContain(UsineApi.Valeur(defi, "Secret")!, Convert.ToBase64String(stocke));
    }

    [Fact]
    public async Task Mauvais_code_refuse_en_401_et_compte()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;
        var bon = await usine.CodeValideAsync("rh.01");
        var faux = bon == "000000" ? "111111" : "000000";

        var r = await SecondFacteurAsync(usine, defi, faux);

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Equal(1, (await usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync())).EchecsSecondFacteur);

        // Un code juste remet le compteur à zéro.
        var ok = await SecondFacteurAsync(usine, defi, bon);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(0, (await usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync())).EchecsSecondFacteur);
    }

    [Fact]
    public async Task Cinq_codes_faux_bloquent_le_second_facteur_meme_avec_le_bon_code()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;
        var bon = await usine.CodeValideAsync("rh.01");
        var faux = bon == "000000" ? "111111" : "000000";

        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await SecondFacteurAsync(usine, defi, faux)).StatusCode);
        var cinquieme = await SecondFacteurAsync(usine, defi, faux);
        Assert.Equal(HttpStatusCode.Forbidden, cinquieme.StatusCode);
        Assert.Contains("Second facteur bloqué après 5 codes erronés : demandez à un administrateur de le réinitialiser.",
            UsineApi.Valeur(await UsineApi.LireXmlAsync(cinquieme), "detail"));

        var avecBonCode = await SecondFacteurAsync(usine, defi, bon);
        Assert.Equal(HttpStatusCode.Forbidden, avecBonCode.StatusCode);

        // La connexion elle-même signale le blocage une fois le mot de passe juste.
        var connexion = await usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml($"<Connexion><Login>rh.01</Login><MotDePasse>{UsineApi.MotDePasse}</MotDePasse></Connexion>"));
        Assert.Equal(HttpStatusCode.Forbidden, connexion.StatusCode);
    }

    [Fact]
    public async Task Un_code_deja_utilise_est_refuse()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;
        var code = await usine.CodeValideAsync("rh.01");

        Assert.Equal(HttpStatusCode.OK, (await SecondFacteurAsync(usine, defi, code)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SecondFacteurAsync(usine, defi, code)).StatusCode);
    }

    [Fact]
    public async Task Defi_expire_refuse()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;
        var code = await usine.CodeValideAsync("rh.01");
        usine.Horloge.Avancer(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        var r = await SecondFacteurAsync(usine, defi, code);

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Defi_refuse_apres_revocation_des_sessions()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;
        var code = await usine.CodeValideAsync("rh.01");
        await usine.BaseAsync(async db =>
        {
            (await db.Employes.SingleAsync()).VersionJeton++;
            return await db.SaveChangesAsync();
        });

        var r = await SecondFacteurAsync(usine, defi, code);

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Employe_desactive_apres_le_defi_refuse()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;
        var code = await usine.CodeValideAsync("rh.01");
        await usine.BaseAsync(async db =>
        {
            (await db.Employes.SingleAsync()).Actif = false;
            return await db.SaveChangesAsync();
        });

        var r = await SecondFacteurAsync(usine, defi, code);

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Defi_falsifie_ou_code_mal_forme_refuse()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await SecondFacteurAsync(usine, defi + "x", "123456")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SecondFacteurAsync(usine, defi, "12")).StatusCode);
    }

    [Fact]
    public async Task Verification_du_mot_de_passe_vraie_et_fausse_sans_toucher_a_la_derniere_connexion()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var jeton = await usine.ConnexionCompleteAsync("rh.01");
        var avant = (await usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync())).DerniereConnexion;

        var vrai = await usine.ClientXml(jeton).PostAsync("api/auth/verification",
            UsineApi.Xml($"<Verification><MotDePasse>{UsineApi.MotDePasse}</MotDePasse></Verification>"));
        var faux = await usine.ClientXml(jeton).PostAsync("api/auth/verification",
            UsineApi.Xml("<Verification><MotDePasse>autre-mot-de-passe</MotDePasse></Verification>"));

        Assert.Equal(HttpStatusCode.OK, vrai.StatusCode);
        Assert.Equal("true", UsineApi.Valeur(await UsineApi.LireXmlAsync(vrai), "Valide"));
        Assert.Equal(HttpStatusCode.OK, faux.StatusCode);
        Assert.Equal("false", UsineApi.Valeur(await UsineApi.LireXmlAsync(faux), "Valide"));
        Assert.Equal(avant, (await usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync())).DerniereConnexion);
    }

    [Fact]
    public async Task Verification_exige_un_jeton_complet()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;

        var sansJeton = await usine.ClientXml().PostAsync("api/auth/verification",
            UsineApi.Xml("<Verification><MotDePasse>x</MotDePasse></Verification>"));
        var avecDefi = await usine.ClientXml(defi).PostAsync("api/auth/verification",
            UsineApi.Xml("<Verification><MotDePasse>x</MotDePasse></Verification>"));

        Assert.Equal(HttpStatusCode.Unauthorized, sansJeton.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, avecDefi.StatusCode);
    }

    [Fact]
    public async Task Le_journal_d_audit_ne_contient_ni_code_ni_secret()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var defi = await ConnexionAsync(usine, "rh.01");
        var secret = UsineApi.Valeur(defi, "Secret")!;
        var code = Totp.Code(Totp.DepuisBase32(secret), Totp.Pas(usine.Horloge.GetUtcNow()));
        await SecondFacteurAsync(usine, UsineApi.Valeur(defi, "Jeton")!, code);

        var journal = await usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().ToListAsync());

        Assert.Contains(journal, j => j.Action.Contains("second-facteur") && j.Ressource.Contains("login=rh.01") && j.Resultat == "200");
        Assert.DoesNotContain(journal, j => j.Ressource.Contains(secret) || j.Ressource.Contains(code) || (j.Motif ?? "").Contains(code));
    }

    [Fact]
    public async Task Un_jeton_d_acces_est_refuse_comme_defi()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var jeton = await usine.ConnexionCompleteAsync("rh.01");
        var code = await usine.CodeValideAsync("rh.01");

        var r = await SecondFacteurAsync(usine, jeton, code);

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Le_meme_code_envoye_en_parallele_ne_donne_qu_un_seul_jeton()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var defi = UsineApi.Valeur(await ConnexionAsync(usine, "rh.01"), "Jeton")!;
        var code = await usine.CodeValideAsync("rh.01");

        // 6 envois simultanés (la limite de 10 appels par minute en laisse 7 après les trois appels de préparation).
        var reponses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SecondFacteurAsync(usine, defi, code)));

        Assert.Single(reponses, r => r.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task Les_ecritures_concurrentes_du_second_facteur_sont_detectees()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        await using var scopeA = usine.Services.CreateAsyncScope();
        await using var scopeB = usine.Services.CreateAsyncScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<StarBankDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<StarBankDbContext>();

        // Deux lectures du même état, puis deux écritures : chaque champ du second facteur est un jeton de concurrence.
        foreach (var modifier in new Action<Employe>[]
                 {
                     e => e.EchecsSecondFacteur++,
                     e => e.SecondFacteurDernierPas = (e.SecondFacteurDernierPas ?? 0) + 1,
                     e => e.SecondFacteurActif = !e.SecondFacteurActif,
                     e => e.SecondFacteurSecret = [1, 2, 3],
                 })
        {
            dbA.ChangeTracker.Clear();
            dbB.ChangeTracker.Clear();
            var a = await dbA.Employes.SingleAsync();
            var b = await dbB.Employes.SingleAsync();
            modifier(a);
            await dbA.SaveChangesAsync();
            b.Nom += " (modifié)";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Changer_le_mot_de_passe_ferme_toutes_les_sessions_y_compris_celle_du_jeton_utilise()
    {
        await using var usine = await UsineAvecEmployeEnroleAsync();
        var autre = await usine.ConnexionCompleteAsync("rh.01");
        var jeton = await usine.ConnexionCompleteAsync("rh.01");
        const string nouveau = "Nouveau-mot-de-passe-2026";

        var r = await usine.ClientXml(jeton).PostAsync("api/auth/mot-de-passe", UsineApi.Xml(
            $"<ChangementMotDePasse><AncienMotDePasse>{UsineApi.MotDePasse}</AncienMotDePasse><NouveauMotDePasse>{nouveau}</NouveauMotDePasse></ChangementMotDePasse>"));

        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await usine.ClientXml(jeton).GetAsync("api/auth/moi")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await usine.ClientXml(autre).GetAsync("api/auth/moi")).StatusCode);
        var sessions = await usine.BaseAsync(db => db.Sessions.AsNoTracking().ToListAsync());
        Assert.All(sessions, s => Assert.NotNull(s.FermeeLe));
        var employe = await usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync());
        Assert.False(employe.DoitChangerMotDePasse);
    }
}
