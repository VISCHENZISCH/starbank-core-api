using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.Api.Tests.Conseil;
using StarBank.Api.Tests.Courriels;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Abstractions;
using StarBank.Application.Courriels;
using StarBank.Application.Employes;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Employes;

/// <summary>Lien à usage unique : un employé choisit son mot de passe, que personne d'autre ne connaît.</summary>
public class LienMotDePasseTests
{
    private const string Motif = "Motif de test suffisamment long pour l'audit";
    private const string Nouveau = "Choisi-par-moi-2026";
    private const string Adresse = "guichet.01@test.bj";

    private sealed class Contexte : IAsyncDisposable
    {
        public CourrielCapture Courriels { get; } = new();
        public UsineApi Usine { get; } = new();
        public HttpClient Http { get; private set; } = null!;

        public static async Task<Contexte> CreerAsync(Role role = Role.RH, Action<UsineApi>? reglage = null)
        {
            var c = new Contexte();
            c.Usine.ServicesSupplementaires = s =>
            {
                s.RemoveAll<IEnvoiCourriel>();
                s.AddSingleton<IEnvoiCourriel>(c.Courriels);
            };
            reglage?.Invoke(c.Usine);
            await c.Usine.AjouterEmployeAsync("auteur.01", role);
            c.Http = c.Usine.ClientXml(await c.Usine.ConnexionCompleteAsync("auteur.01"));
            return c;
        }

        /// <summary>Guichetier déjà en service, second facteur actif, avec une adresse.</summary>
        public Task<Employe> CibleAsync(Action<Employe>? reglage = null) =>
            Usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e =>
            {
                e.Email = Adresse;
                e.SecondFacteurActif = true;
                e.DerniereConnexion = Usine.Horloge.GetUtcNow().UtcDateTime.AddDays(-1);
                reglage?.Invoke(e);
            });

        public Task<HttpResponseMessage> DemanderAsync(Guid id) =>
            Http.PostAsync($"api/employes/{id}/lien-mot-de-passe", UsineApi.Xml($"<ChangementEtat><Motif>{Motif}</Motif></ChangementEtat>"));

        public Task<HttpResponseMessage> ChangerAdresseAsync(Guid id, string adresse) =>
            Http.PutAsync($"api/employes/{id}/courriel",
                UsineApi.Xml($"<ModificationCourriel><Email>{adresse}</Email><Motif>{Motif}</Motif></ModificationCourriel>"));

        public async Task EnvoyerAsync()
        {
            await using var scope = Usine.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FileCourriels>().EnvoyerEnAttenteAsync(CancellationToken.None);
        }

        /// <summary>Demande un lien, vide la file et rend le jeton lu dans l'e-mail.</summary>
        public async Task<string> LienAsync(Guid id)
        {
            Assert.Equal(HttpStatusCode.OK, (await DemanderAsync(id)).StatusCode);
            await EnvoyerAsync();
            return DernierJeton();
        }

        public string DernierJeton()
        {
            const string debut = "https://back-office.test/ChoisirMotDePasse#";
            var ligne = Courriels.Envoyes[^1].Message.Split('\n').Single(l => l.StartsWith(debut, StringComparison.Ordinal));
            return ligne[debut.Length..];
        }

        public Task<HttpResponseMessage> ChoisirAsync(string jeton, string motDePasse = Nouveau) =>
            Usine.ClientXml().PostAsync("api/auth/choix-mot-de-passe",
                UsineApi.Xml($"<ChoixMotDePasse><Jeton>{jeton}</Jeton><NouveauMotDePasse>{motDePasse}</NouveauMotDePasse></ChoixMotDePasse>"));

        public async Task<HttpStatusCode> ConnexionAsync(string motDePasse, string login = "guichet.01") =>
            (await Usine.ClientXml().PostAsync("api/auth/connexion",
                UsineApi.Xml($"<Connexion><Login>{login}</Login><MotDePasse>{motDePasse}</MotDePasse></Connexion>"))).StatusCode;

        public Task<Employe> LireAsync(Guid id) => Usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync(e => e.Id == id));

        public async Task RefuseAsync(string jeton)
        {
            var r = await ChoisirAsync(jeton);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
            Assert.Equal("LienInvalide", UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "code"));
        }

        public ValueTask DisposeAsync() => Usine.DisposeAsync();
    }

    [Fact]
    public async Task Le_lien_ne_sert_qu_une_fois_et_l_ancien_mot_de_passe_reste_valable_jusque_la()
    {
        await using var c = await Contexte.CreerAsync();
        var cible = await c.CibleAsync(e =>
        {
            e.DoitChangerMotDePasse = true;
            e.EchecsMotDePasse = 3;
        });

        var jeton = await c.LienAsync(cible.Id);
        Assert.Equal(HttpStatusCode.OK, await c.ConnexionAsync(UsineApi.MotDePasse));

        var version = (await c.LireAsync(cible.Id)).VersionJeton;
        Assert.Equal(HttpStatusCode.NoContent, (await c.ChoisirAsync(jeton)).StatusCode);

        var apres = await c.LireAsync(cible.Id);
        Assert.Equal((false, 0, version + 1, (string?)null), (apres.DoitChangerMotDePasse, apres.EchecsMotDePasse, apres.VersionJeton, apres.LienEmpreinte));
        Assert.Equal(HttpStatusCode.Unauthorized, await c.ConnexionAsync(UsineApi.MotDePasse));
        Assert.Equal(HttpStatusCode.OK, await c.ConnexionAsync(Nouveau));
        await c.RefuseAsync(jeton);
    }

    [Fact]
    public async Task Le_second_facteur_reste_demande_et_les_sessions_ouvertes_sont_fermees()
    {
        await using var c = await Contexte.CreerAsync();
        var cible = await c.Usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e => e.Email = Adresse);
        var session = c.Usine.ClientXml(await c.Usine.ConnexionCompleteAsync("guichet.01"));
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("api/auth/moi")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await c.ChoisirAsync(await c.LienAsync(cible.Id))).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("api/auth/moi")).StatusCode);
        Assert.True((await c.LireAsync(cible.Id)).SecondFacteurActif);
        var r = await c.Usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml($"<Connexion><Login>guichet.01</Login><MotDePasse>{Nouveau}</MotDePasse></Connexion>"));
        Assert.Equal("Code", UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "Etape"));
    }

    [Fact]
    public async Task Le_lien_expire_au_bout_de_quinze_minutes()
    {
        await using var c = await Contexte.CreerAsync();
        var cible = await c.CibleAsync();

        var jeton = await c.LienAsync(cible.Id);
        c.Usine.Horloge.Avancer(Employe.DureeLien);
        await c.RefuseAsync(jeton);

        jeton = await c.LienAsync(cible.Id);
        c.Usine.Horloge.Avancer(Employe.DureeLien - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.NoContent, (await c.ChoisirAsync(jeton)).StatusCode);
    }

    [Fact]
    public async Task Un_nouveau_lien_annule_le_precedent_des_la_demande()
    {
        await using var c = await Contexte.CreerAsync();
        var cible = await c.CibleAsync();
        var premier = await c.LienAsync(cible.Id);

        c.Usine.Horloge.Avancer(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await c.DemanderAsync(cible.Id)).StatusCode);
        await c.RefuseAsync(premier); // le second n'est pas encore parti

        await c.EnvoyerAsync();
        await c.RefuseAsync(premier);
        Assert.Equal(HttpStatusCode.NoContent, (await c.ChoisirAsync(c.DernierJeton())).StatusCode);
    }

    [Fact]
    public async Task Un_mot_de_passe_refuse_ne_consomme_pas_le_lien()
    {
        await using var c = await Contexte.CreerAsync();
        var jeton = await c.LienAsync((await c.CibleAsync()).Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.ChoisirAsync(jeton, "court")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.ChoisirAsync(jeton)).StatusCode);
    }

    [Theory]
    [InlineData("desactiver")]
    [InlineData("reinitialiser-second-facteur")]
    [InlineData("reinitialiser-mot-de-passe")]
    [InlineData("courriel")]
    public async Task Une_action_sur_le_compte_annule_le_lien(string action)
    {
        await using var c = await Contexte.CreerAsync(Role.Administrateur);
        var cible = await c.CibleAsync();
        var jeton = await c.LienAsync(cible.Id);

        var r = action switch
        {
            "courriel" => await c.ChangerAdresseAsync(cible.Id, "autre@test.bj"),
            "reinitialiser-mot-de-passe" => await c.Http.PostAsync($"api/employes/{cible.Id}/{action}", UsineApi.Xml(
                $"<Reinitialisation><NouveauMotDePasse>Provisoire-2026-xyz</NouveauMotDePasse><Motif>{Motif}</Motif></Reinitialisation>")),
            _ => await c.Http.PostAsync($"api/employes/{cible.Id}/{action}", UsineApi.Xml($"<ChangementEtat><Motif>{Motif}</Motif></ChangementEtat>"))
        };

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        await c.RefuseAsync(jeton);
    }

    [Fact]
    public async Task Un_employe_desactive_ou_une_adresse_changee_avant_l_envoi_ne_recoit_rien()
    {
        await using var c = await Contexte.CreerAsync();
        var cible = await c.CibleAsync();
        await c.DemanderAsync(cible.Id);
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Employes.SingleAsync(e => e.Id == cible.Id)).Email = "autre@test.bj";
            return await db.SaveChangesAsync();
        });

        await c.EnvoyerAsync();

        Assert.Empty(c.Courriels.Envoyes);
        var ligne = await c.Usine.BaseAsync(db => db.Courriels.AsNoTracking().SingleAsync());
        Assert.Equal((StatutCourriel.Abandonne, FileCourriels.CauseSansObjet), (ligne.Statut, ligne.Cause));
    }

    [Fact]
    public async Task Creation_sans_mot_de_passe_envoie_le_lien_et_personne_ne_peut_se_connecter_avant()
    {
        await using var c = await Contexte.CreerAsync();

        var r = await c.Http.PostAsync("api/employes", UsineApi.Xml(
            "<NouvelEmploye><Matricule>GCH-900</Matricule><Nom>Aïcha Dossou</Nom><Login>aicha.dossou</Login>" +
            "<Email>aicha@test.bj</Email><Role>Guichetier</Role></NouvelEmploye>"));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("aicha@test.bj", UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "Email"));
        await c.EnvoyerAsync();

        var (adresse, _, message) = Assert.Single(c.Courriels.Envoyes);
        Assert.Equal("aicha@test.bj", adresse);
        Assert.DoesNotContain("aicha.dossou", message);
        Assert.Equal(HttpStatusCode.NoContent, (await c.ChoisirAsync(c.DernierJeton())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await c.ConnexionAsync(Nouveau, "aicha.dossou"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<Email>pas une adresse</Email>")]
    [InlineData("<Email>Aicha &lt;aicha@test.bj&gt;</Email>")]
    [InlineData("<Email>aicha@test.bj</Email><MotDePasse>court</MotDePasse>")]
    public async Task Creation_exige_une_adresse_valable_ou_un_mot_de_passe_assez_long(string champs)
    {
        await using var c = await Contexte.CreerAsync();
        var r = await c.Http.PostAsync("api/employes", UsineApi.Xml(
            $"<NouvelEmploye><Matricule>GCH-900</Matricule><Nom>Aïcha</Nom><Login>aicha.dossou</Login>{champs}<Role>Guichetier</Role></NouvelEmploye>"));

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(await c.Usine.BaseAsync(db => db.Courriels.ToListAsync()));
    }

    [Fact]
    public async Task La_rh_renvoie_un_lien_a_un_compte_jamais_utilise_mais_pas_a_un_compte_a_reenroler()
    {
        await using var c = await Contexte.CreerAsync();
        var neuf = await c.Usine.AjouterEmployeAsync("neuf.01", Role.Guichetier, e => e.Email = "neuf@test.bj");
        Assert.Equal(HttpStatusCode.OK, (await c.DemanderAsync(neuf.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.ChangerAdresseAsync(neuf.Id, "neuf.corrige@test.bj")).StatusCode);

        // Second facteur réinitialisé : qui reçoit le lien pourrait lier sa propre application.
        var cible = await c.CibleAsync(e => e.SecondFacteurActif = false);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.DemanderAsync(cible.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.ChangerAdresseAsync(cible.Id, "pirate@test.bj")).StatusCode);
        Assert.Equal(Adresse, (await c.LireAsync(cible.Id)).Email);
    }

    [Fact]
    public async Task Demande_refusee_sans_adresse_sur_un_compte_desactive_ou_sur_soi_meme()
    {
        await using var c = await Contexte.CreerAsync();
        var cible = await c.CibleAsync(e => e.Email = null);
        var sans = await c.DemanderAsync(cible.Id);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sans.StatusCode);
        Assert.Equal("CourrielManquant", UsineApi.Valeur(await UsineApi.LireXmlAsync(sans), "code"));

        var inactif = await c.Usine.AjouterEmployeAsync("guichet.02", Role.Guichetier, e => (e.Actif, e.Email) = (false, "g2@test.bj"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.DemanderAsync(inactif.Id)).StatusCode);

        var moi = await c.Usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Login == "auteur.01"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.ChangerAdresseAsync(moi.Id, "moi@test.bj")).StatusCode);
    }

    [Fact]
    public async Task Le_changement_d_adresse_previent_l_ancienne()
    {
        await using var c = await Contexte.CreerAsync();
        var cible = await c.CibleAsync();

        Assert.Equal(HttpStatusCode.OK, (await c.ChangerAdresseAsync(cible.Id, "nouvelle@test.bj")).StatusCode);
        await c.EnvoyerAsync();

        var (adresse, _, message) = Assert.Single(c.Courriels.Envoyes);
        Assert.Equal(Adresse, adresse);
        Assert.DoesNotContain("nouvelle@test.bj", message);
        Assert.Equal(HttpStatusCode.Conflict, (await c.ChangerAdresseAsync(cible.Id, " Nouvelle@test.bj ")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await c.ChangerAdresseAsync(cible.Id, "")).StatusCode);
        Assert.Null((await c.LireAsync(cible.Id)).Email);
    }

    [Fact]
    public async Task Le_jeton_n_est_ni_en_base_ni_dans_les_journaux_et_l_usage_est_trace()
    {
        var journaux = new JournalCapture();
        await using var c = await Contexte.CreerAsync(reglage: u =>
        {
            u.Configuration["Logging:LogLevel:Default"] = "Trace";
            u.ServicesSupplementaires += s => s.AddSingleton<ILoggerProvider>(journaux);
        });
        var cible = await c.CibleAsync();

        var jeton = await c.LienAsync(cible.Id);
        Assert.Equal(LienMotDePasse.Longueur, jeton.Length);
        Assert.Equal(LienMotDePasse.Empreinte(jeton), (await c.LireAsync(cible.Id)).LienEmpreinte);
        await c.ChoisirAsync(jeton);

        Assert.NotEmpty(journaux.Lignes);
        Assert.DoesNotContain(journaux.Lignes, l => l.Contains(jeton) || l.Contains(Nouveau));
        var trace = Assert.Single(await c.Usine.BaseAsync(db => db.JournauxAudit.ToListAsync()), j => j.Action.Contains("choix-mot-de-passe"));
        Assert.Equal((cible.Id, "204"), (trace.EmployeId, trace.Resultat));

        var journal = await UsineApi.LireXmlAsync(await c.Http.GetAsync($"api/employes/{cible.Id}/journal"));
        Assert.Contains("choix-mot-de-passe", journal.ToString());
        Assert.Contains("lien-mot-de-passe", journal.ToString());
    }

    [Theory]
    [InlineData("https://10.10.30.10/", true)]
    [InlineData("https://starbank.exemple.bj/bo", true)]
    [InlineData("http://localhost:5081", true)]
    [InlineData("http://10.10.30.10/", false)]
    [InlineData("", false)]
    [InlineData("10.10.30.10", false)]
    public void L_adresse_du_back_office_est_en_https(string adresse, bool valable) =>
        Assert.Equal(valable, new BackOfficeOptions { Adresse = adresse }.Coherente());

    [Fact]
    public async Task Sans_adresse_du_back_office_l_api_refuse_de_demarrer()
    {
        await using var usine = new UsineApi();
        usine.Configuration["BackOffice:Adresse"] = "";
        Assert.Throws<OptionsValidationException>(() => usine.CreateClient());
    }
}
