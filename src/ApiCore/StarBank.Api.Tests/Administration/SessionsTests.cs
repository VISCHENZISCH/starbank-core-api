using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Administration;

public class SessionsTests
{
    private const string Motif = "Motif de test suffisamment long pour l'audit";

    [Fact]
    public async Task La_connexion_ouvre_une_session_dont_l_identifiant_est_dans_le_jeton()
    {
        await using var usine = BaseAdministration.UsineAvecAdresses();
        var guichetier = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        var jeton = await usine.ConnexionDepuisAsync("guichet.01", "10.10.30.21");

        var session = await usine.SessionAsync(BaseAdministration.Sid(jeton));
        Assert.Equal(guichetier.Id, session.EmployeId);
        Assert.Equal("10.10.30.21", session.AdresseIp);
        Assert.Equal(usine.Horloge.GetUtcNow().UtcDateTime, session.OuverteLe);
        Assert.Equal(session.OuverteLe, session.DerniereActivite);
        Assert.Equal(session.OuverteLe.AddMinutes(StarBank.Api.Securite.JwtOptions.DureeParDefautMinutes), session.ExpireLe);
        Assert.Null(session.FermeeLe);
        Assert.Null(session.Fermeture);
        Assert.Equal(HttpStatusCode.OK, await BaseAdministration.StatutMoiAsync(usine, jeton));
    }

    [Fact]
    public async Task Chaque_connexion_a_sa_propre_session()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        var premier = await usine.ConnexionCompleteAsync("guichet.01");
        var second = await usine.ConnexionCompleteAsync("guichet.01");

        Assert.NotEqual(BaseAdministration.Sid(premier), BaseAdministration.Sid(second));
        Assert.Equal(2, await usine.BaseAsync(db => db.Sessions.CountAsync()));
    }

    [Fact]
    public async Task Un_jeton_sans_sid_est_refuse()
    {
        await using var usine = new UsineApi();
        var employe = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        Assert.Equal(HttpStatusCode.Unauthorized,
            await BaseAdministration.StatutMoiAsync(usine, BaseAdministration.JetonSansSid(usine, employe)));
    }

    [Fact]
    public async Task Un_jeton_dont_la_session_est_inconnue_est_refuse()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        await usine.BaseAsync(async db =>
        {
            db.Sessions.RemoveRange(db.Sessions);
            return await db.SaveChangesAsync();
        });

        Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
    }

    [Fact]
    public async Task La_deconnexion_ferme_la_session_et_le_jeton_ne_sert_plus()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");
        var autre = await usine.ConnexionCompleteAsync("guichet.01");

        var r = await usine.ClientXml(jeton).PostAsync("api/auth/deconnexion", null);

        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        var session = await usine.SessionAsync(BaseAdministration.Sid(jeton));
        Assert.Equal(FermetureSession.Deconnexion, session.Fermeture);
        Assert.Equal(usine.Horloge.GetUtcNow().UtcDateTime, session.FermeeLe);
        Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
        // L'autre poste de l'employé reste connecté.
        Assert.Equal(HttpStatusCode.OK, await BaseAdministration.StatutMoiAsync(usine, autre));
    }

    [Fact]
    public async Task Un_jeton_de_session_fermee_recoit_le_defi_Bearer_qui_declenche_la_deconnexion_du_back_office()
    {
        // Contrat lu par JetonApiHandler (back-office) : 401 + « WWW-Authenticate: Bearer » = jeton refusé, l'employé est déconnecté ;
        // un 401 métier (ancien mot de passe faux) n'a pas ce défi et ne doit pas déconnecter.
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        var metier = await usine.ClientXml(jeton).PostAsync("api/auth/mot-de-passe", UsineApi.Xml(
            "<ChangementMotDePasse><AncienMotDePasse>pas-le-bon-mot-de-passe</AncienMotDePasse><NouveauMotDePasse>Nouveau-mot-de-passe-2026</NouveauMotDePasse></ChangementMotDePasse>"));
        Assert.Equal(HttpStatusCode.Unauthorized, metier.StatusCode);
        Assert.DoesNotContain(metier.Headers.WwwAuthenticate, d => d.Scheme == "Bearer");

        await usine.ClientXml(jeton).PostAsync("api/auth/deconnexion", null);
        var refuse = await usine.ClientXml(jeton).GetAsync("api/auth/moi");
        Assert.Equal(HttpStatusCode.Unauthorized, refuse.StatusCode);
        Assert.Contains(refuse.Headers.WwwAuthenticate, d => d.Scheme == "Bearer");
    }

    [Fact]
    public async Task Une_session_expiree_est_refusee_meme_si_le_jeton_semble_valable()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");
        var sid = BaseAdministration.Sid(jeton);
        await usine.BaseAsync(async db =>
        {
            var s = await db.Sessions.FirstAsync(x => x.Id == sid);
            s.ExpireLe = usine.Horloge.GetUtcNow().UtcDateTime.AddSeconds(-1);
            return await db.SaveChangesAsync();
        });

        Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
    }

    [Fact]
    public async Task Le_jeton_expire_avec_la_duree_de_vie_configuree()
    {
        await using var usine = new UsineApi();
        usine.Configuration["Jwt:DureeMinutes"] = "10";
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        usine.Horloge.Avancer(TimeSpan.FromMinutes(11));

        Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
    }

    [Fact]
    public async Task La_revocation_ferme_toutes_les_sessions_de_l_employe()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonAdmin = await usine.ConnexionCompleteAsync("admin.01");
        var poste1 = await usine.ConnexionCompleteAsync("guichet.01");
        var poste2 = await usine.ConnexionCompleteAsync("guichet.01");

        var r = await usine.ClientXml(jetonAdmin).PostAsync($"api/admin/employes/{cible.Id}/revoquer-sessions", null);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        foreach (var jeton in new[] { poste1, poste2 })
        {
            var s = await usine.SessionAsync(BaseAdministration.Sid(jeton));
            Assert.Equal(FermetureSession.Revocation, s.Fermeture);
            Assert.NotNull(s.FermeeLe);
            Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
        }
        // La session de l'administrateur n'est pas touchée.
        Assert.Null((await usine.SessionAsync(BaseAdministration.Sid(jetonAdmin))).FermeeLe);
    }

    [Fact]
    public async Task La_desactivation_ferme_les_sessions_de_l_employe()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonRh = await usine.ConnexionCompleteAsync("rh.01");
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        var r = await usine.ClientXml(jetonRh).PostAsync($"api/employes/{cible.Id}/desactiver",
            UsineApi.Xml($"<ChangementEtat><Motif>{Motif}</Motif></ChangementEtat>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var s = await usine.SessionAsync(BaseAdministration.Sid(jeton));
        Assert.Equal(FermetureSession.Desactivation, s.Fermeture);
    }

    [Fact]
    public async Task Le_changement_de_role_ferme_les_sessions_de_l_employe()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonRh = await usine.ConnexionCompleteAsync("rh.01");
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        var r = await usine.ClientXml(jetonRh).PutAsync($"api/employes/{cible.Id}/role",
            UsineApi.Xml("<ChangementRole><Role>Conseiller</Role><Motif>Motif de test suffisamment long pour l'audit</Motif></ChangementRole>"));
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(FermetureSession.ChangementRole, (await usine.SessionAsync(BaseAdministration.Sid(jeton))).Fermeture);
        Assert.Equal(0, await usine.BaseAsync(db => db.Sessions.CountAsync(s => s.EmployeId == cible.Id && s.FermeeLe == null)));
    }

    [Fact]
    public async Task Le_mot_de_passe_seul_n_ouvre_aucune_session()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        var r = await usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml($"<Connexion><Login>guichet.01</Login><MotDePasse>{UsineApi.MotDePasse}</MotDePasse></Connexion>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(0, await usine.BaseAsync(db => db.Sessions.CountAsync()));
    }

    [Fact]
    public async Task La_reinitialisation_du_mot_de_passe_ferme_les_sessions_de_l_employe()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonRh = await usine.ConnexionCompleteAsync("rh.01");
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        var r = await usine.ClientXml(jetonRh).PostAsync($"api/employes/{cible.Id}/reinitialiser-mot-de-passe",
            UsineApi.Xml($"<Reinitialisation><Motif>{Motif}</Motif><NouveauMotDePasse>Provisoire-2026-xyz</NouveauMotDePasse></Reinitialisation>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(FermetureSession.ReinitialisationMotDePasse, (await usine.SessionAsync(BaseAdministration.Sid(jeton))).Fermeture);
        Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
    }

    [Fact]
    public async Task La_reinitialisation_du_second_facteur_ferme_les_sessions_de_l_employe()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        await usine.AjouterEmployeAsync("admin.02", Role.Administrateur);
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonAdmin = await usine.ConnexionCompleteAsync("admin.02"); // réservé à l'administrateur
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        var r = await usine.ClientXml(jetonAdmin).PostAsync($"api/employes/{cible.Id}/reinitialiser-second-facteur",
            UsineApi.Xml($"<ChangementEtat><Motif>{Motif}</Motif></ChangementEtat>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(FermetureSession.ReinitialisationSecondFacteur, (await usine.SessionAsync(BaseAdministration.Sid(jeton))).Fermeture);
        Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
    }

    [Theory]
    [InlineData(FermetureSession.Desactivation)]
    [InlineData(FermetureSession.ChangementRole)]
    [InlineData(FermetureSession.ReinitialisationMotDePasse)]
    [InlineData(FermetureSession.ReinitialisationSecondFacteur)]
    public void Le_plus_long_motif_de_fermeture_tient_dans_la_colonne(FermetureSession motif)
    {
        using var db = new StarBank.Infrastructure.Persistence.StarBankDbContext(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<StarBank.Infrastructure.Persistence.StarBankDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var colonne = db.Model.FindEntityType(typeof(StarBank.Domain.Entities.SessionEmploye))!.FindProperty("Fermeture")!;
        Assert.True(motif.ToString().Length <= colonne.GetMaxLength());
    }

    [Fact]
    public async Task La_derniere_activite_n_est_ecrite_qu_une_fois_par_minute()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");
        var sid = BaseAdministration.Sid(jeton);
        var ouverture = (await usine.SessionAsync(sid)).DerniereActivite;

        usine.Horloge.Avancer(TimeSpan.FromSeconds(30));
        await BaseAdministration.StatutMoiAsync(usine, jeton);
        Assert.Equal(ouverture, (await usine.SessionAsync(sid)).DerniereActivite);

        usine.Horloge.Avancer(TimeSpan.FromSeconds(31));
        await BaseAdministration.StatutMoiAsync(usine, jeton);
        var apres = (await usine.SessionAsync(sid)).DerniereActivite;
        Assert.Equal(usine.Horloge.GetUtcNow().UtcDateTime, apres);

        usine.Horloge.Avancer(TimeSpan.FromSeconds(20));
        await BaseAdministration.StatutMoiAsync(usine, jeton);
        Assert.Equal(apres, (await usine.SessionAsync(sid)).DerniereActivite);
    }

    [Fact]
    public async Task La_liste_donne_les_sessions_ouvertes_les_plus_actives_d_abord_et_marque_la_courante()
    {
        await using var usine = BaseAdministration.UsineAvecAdresses();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var jetonAdmin = await usine.ConnexionDepuisAsync("admin.01", "10.10.30.2");
        var fermee = await usine.ConnexionDepuisAsync("rh.01", "10.10.30.9");
        await usine.ClientXml(fermee).PostAsync("api/auth/deconnexion", null);
        usine.Horloge.Avancer(TimeSpan.FromMinutes(5));
        var jetonGuichet = await usine.ConnexionDepuisAsync("guichet.01", "10.10.30.21");
        // Une minute plus tard, l'administrateur est le plus récemment actif (sa dernière activité est mise à jour par cet appel).
        usine.Horloge.Avancer(TimeSpan.FromMinutes(1));
        var sidAdmin = BaseAdministration.Sid(jetonAdmin);
        var sidGuichet = BaseAdministration.Sid(jetonGuichet);

        var r = await usine.ClientXml(jetonAdmin).GetAsync("api/admin/sessions");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var racine = await UsineApi.LireXmlAsync(r);
        Assert.Equal("Sessions", racine.Name.LocalName);
        var lignes = racine.Elements("Session").ToList();
        Assert.Equal(2, lignes.Count);
        Assert.Equal(sidAdmin.ToString(), lignes[0].Element("Id")!.Value);
        Assert.Equal("true", lignes[0].Element("Courante")!.Value);
        Assert.Equal("admin.01", lignes[0].Element("Login")!.Value);
        Assert.Equal("Administrateur", lignes[0].Element("Role")!.Value);
        Assert.Equal("10.10.30.2", lignes[0].Element("AdresseIp")!.Value);
        Assert.Equal(sidGuichet.ToString(), lignes[1].Element("Id")!.Value);
        Assert.Equal("false", lignes[1].Element("Courante")!.Value);
        Assert.Equal("Guichetier", lignes[1].Element("Role")!.Value);
        foreach (var nom in new[] { "EmployeId", "OuverteLe", "DerniereActivite", "ExpireLe" })
            Assert.NotNull(lignes[0].Element(nom));
    }

    [Fact]
    public async Task La_liste_est_reservee_a_l_administrateur()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        Assert.Equal(HttpStatusCode.Forbidden, (await usine.ClientXml(jeton).GetAsync("api/admin/sessions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await usine.ClientXml(jeton).PostAsync($"api/admin/sessions/{Guid.NewGuid()}/fermer", null)).StatusCode);
    }

    [Fact]
    public async Task La_liste_exclut_les_sessions_expirees()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonAdmin = await usine.ConnexionCompleteAsync("admin.01");
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");
        var sid = BaseAdministration.Sid(jeton);
        await usine.BaseAsync(async db =>
        {
            (await db.Sessions.FirstAsync(s => s.Id == sid)).ExpireLe = usine.Horloge.GetUtcNow().UtcDateTime.AddMinutes(-1);
            return await db.SaveChangesAsync();
        });

        var racine = await UsineApi.LireXmlAsync(await usine.ClientXml(jetonAdmin).GetAsync("api/admin/sessions"));

        Assert.Single(racine.Elements("Session"));
    }

    [Fact]
    public async Task Fermer_une_session_la_coupe_et_repond_204()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonAdmin = await usine.ConnexionCompleteAsync("admin.01");
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");
        var sid = BaseAdministration.Sid(jeton);

        var r = await usine.ClientXml(jetonAdmin).PostAsync($"api/admin/sessions/{sid}/fermer", null);

        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        var s = await usine.SessionAsync(sid);
        Assert.Equal(FermetureSession.Administrateur, s.Fermeture);
        Assert.Equal(usine.Horloge.GetUtcNow().UtcDateTime, s.FermeeLe);
        Assert.Equal(HttpStatusCode.Unauthorized, await BaseAdministration.StatutMoiAsync(usine, jeton));
    }

    [Fact]
    public async Task Fermer_une_session_inconnue_donne_404()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var jetonAdmin = await usine.ConnexionCompleteAsync("admin.01");

        var r = await usine.ClientXml(jetonAdmin).PostAsync($"api/admin/sessions/{Guid.NewGuid()}/fermer", null);

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task Fermer_deux_fois_ou_une_session_expiree_donne_422_SessionFermee()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var jetonAdmin = await usine.ConnexionCompleteAsync("admin.01");
        var sid = BaseAdministration.Sid(await usine.ConnexionCompleteAsync("guichet.01"));
        var sidExpiree = BaseAdministration.Sid(await usine.ConnexionCompleteAsync("rh.01"));
        await usine.BaseAsync(async db =>
        {
            (await db.Sessions.FirstAsync(s => s.Id == sidExpiree)).ExpireLe = usine.Horloge.GetUtcNow().UtcDateTime.AddMinutes(-1);
            return await db.SaveChangesAsync();
        });
        var client = usine.ClientXml(jetonAdmin);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"api/admin/sessions/{sid}/fermer", null)).StatusCode);

        foreach (var cible in new[] { sid, sidExpiree })
        {
            var r = await client.PostAsync($"api/admin/sessions/{cible}/fermer", null);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
            Assert.Equal("SessionFermee", UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "code"));
        }
    }

    [Fact]
    public async Task L_administrateur_ne_peut_pas_fermer_sa_propre_session()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var jetonAdmin = await usine.ConnexionCompleteAsync("admin.01");
        var sid = BaseAdministration.Sid(jetonAdmin);

        var r = await usine.ClientXml(jetonAdmin).PostAsync($"api/admin/sessions/{sid}/fermer", null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal("SessionCourante", UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "code"));
        Assert.Null((await usine.SessionAsync(sid)).FermeeLe);
    }

    [Fact]
    public async Task La_derniere_adresse_ip_suit_la_derniere_connexion_et_sort_dans_l_employe()
    {
        await using var usine = BaseAdministration.UsineAvecAdresses();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var guichetier = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jetonRh = await usine.ConnexionDepuisAsync("rh.01", "10.10.30.5");

        // Jamais connecté : l'élément est omis.
        var avant = await UsineApi.LireXmlAsync(await usine.ClientXml(jetonRh).GetAsync($"api/employes/{guichetier.Id}"));
        Assert.Null(avant.Element("DerniereAdresseIp"));

        await usine.ConnexionDepuisAsync("guichet.01", "10.10.30.21");
        var premiere = await UsineApi.LireXmlAsync(await usine.ClientXml(jetonRh).GetAsync($"api/employes/{guichetier.Id}"));
        Assert.Equal("10.10.30.21", premiere.Element("DerniereAdresseIp")!.Value);

        usine.Horloge.Avancer(TimeSpan.FromMinutes(2));
        await usine.ConnexionDepuisAsync("guichet.01", "10.10.30.44");
        var liste = await UsineApi.LireXmlAsync(await usine.ClientXml(jetonRh).GetAsync("api/employes"));
        var ligne = liste.Elements("Employe").First(e => e.Element("Login")!.Value == "guichet.01");
        Assert.Equal("10.10.30.44", ligne.Element("DerniereAdresseIp")!.Value);
        Assert.NotNull(ligne.Element("DerniereConnexion"));
    }
}
