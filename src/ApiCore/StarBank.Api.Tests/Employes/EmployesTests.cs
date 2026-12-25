using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Employes;

public class EmployesTests
{
    private const string Motif = "Motif de test suffisamment long pour l'audit";

    private static string Corps(string motif = Motif) => $"<ChangementEtat><Motif>{motif}</Motif></ChangementEtat>";

    private static string Creation(string matricule, string login, string role = "Guichetier") =>
        $"<NouvelEmploye><Matricule>{matricule}</Matricule><Nom>Nouvel employé</Nom><Login>{login}</Login>" +
        $"<MotDePasse>Provisoire-2026-xyz</MotDePasse><Role>{role}</Role></NouvelEmploye>";

    private static async Task<(UsineApi Usine, HttpClient Rh, Employe EmployeRh)> PreparerAsync(Role role = Role.RH)
    {
        var usine = new UsineApi();
        var rh = await usine.AjouterEmployeAsync("rh.01", role);
        return (usine, usine.ClientXml(await ConnexionTests.JetonAsync(usine, "rh.01")), rh);
    }

    // ---------- Lecture ----------

    [Fact]
    public async Task Liste_et_fiche_exposent_les_nouveaux_champs()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cree = new DateTime(2026, 3, 2, 8, 30, 0, DateTimeKind.Utc);
        var connexion = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        var agent = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e =>
        {
            e.CreeLe = cree; e.DerniereConnexion = connexion; e.SecondFacteurActif = true; e.EchecsSecondFacteur = 5;
        });
        var neuf = await usine.AjouterEmployeAsync("guichet.02", Role.Guichetier);

        var fiche = await UsineApi.LireXmlAsync(await rh.GetAsync($"api/employes/{agent.Id}"));
        Assert.Equal("true", UsineApi.Valeur(fiche, "SecondFacteurActif"));
        Assert.Equal("true", UsineApi.Valeur(fiche, "SecondFacteurBloque"));
        Assert.Equal(cree, DateTime.Parse(UsineApi.Valeur(fiche, "CreeLe")!).ToUniversalTime());
        Assert.Equal(connexion, DateTime.Parse(UsineApi.Valeur(fiche, "DerniereConnexion")!).ToUniversalTime());

        var liste = await UsineApi.LireXmlAsync(await rh.GetAsync("api/employes"));
        var vierge = liste.Elements().Single(e => UsineApi.Valeur(e, "Login") == "guichet.02");
        Assert.Equal("false", UsineApi.Valeur(vierge, "SecondFacteurActif"));
        Assert.Equal("false", UsineApi.Valeur(vierge, "SecondFacteurBloque"));
        Assert.Equal(neuf.Id.ToString(), UsineApi.Valeur(vierge, "Id"));
    }

    [Fact]
    public async Task Un_conseiller_recoit_403_sur_toutes_les_routes()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("conseil.01", Role.Conseiller);
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var client = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "conseil.01"));

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/employes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"api/employes/{cible.Id}/journal")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsync($"api/employes/{cible.Id}/reinitialiser-second-facteur", UsineApi.Xml(Corps()))).StatusCode);
    }

    // ---------- Motif ----------

    [Theory]
    [InlineData("desactiver")]
    [InlineData("reactiver")]
    [InlineData("reinitialiser-second-facteur")]
    public async Task Motif_obligatoire_sur_les_actions_sensibles(string action)
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        foreach (var corps in new[] { "<ChangementEtat><Motif/></ChangementEtat>", Corps("trop court"), Corps(new string('x', 501)) })
        {
            var r = await rh.PostAsync($"api/employes/{cible.Id}/{action}", UsineApi.Xml(corps));
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        Assert.True((await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Id == cible.Id))).Actif);
    }

    [Fact]
    public async Task Reinitialisation_du_mot_de_passe_exige_un_motif()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e => e.SecondFacteurActif = true);
        var url = $"api/employes/{cible.Id}/reinitialiser-mot-de-passe";

        var sans = await rh.PostAsync(url, UsineApi.Xml("<Reinitialisation><NouveauMotDePasse>Nouveau-provisoire-1</NouveauMotDePasse></Reinitialisation>"));
        Assert.Equal(HttpStatusCode.BadRequest, sans.StatusCode);

        var avec = await rh.PostAsync(url, UsineApi.Xml(
            $"<Reinitialisation><NouveauMotDePasse>Nouveau-provisoire-1</NouveauMotDePasse><Motif>{Motif}</Motif></Reinitialisation>"));
        Assert.Equal(HttpStatusCode.OK, avec.StatusCode);
        Assert.True((await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Id == cible.Id))).DoitChangerMotDePasse);
        Assert.Contains(await usine.BaseAsync(db => db.JournauxAudit.ToListAsync()), j => j.Motif == Motif && j.Action.Contains("reinitialiser-mot-de-passe"));
    }

    [Fact]
    public async Task Le_motif_est_enregistre_dans_le_journal_d_audit()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        var r = await rh.PostAsync($"api/employes/{cible.Id}/desactiver", UsineApi.Xml(Corps($"  {Motif}  ")));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.False((await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Id == cible.Id))).Actif);
        var ligne = (await usine.BaseAsync(db => db.JournauxAudit.ToListAsync()))
            .Single(j => j.Action.StartsWith("POST") && j.Action.Contains("desactiver"));
        Assert.Equal(Motif, ligne.Motif);
        Assert.Equal("200", ligne.Resultat);
    }

    // ---------- Second facteur ----------

    [Fact]
    public async Task Reinitialiser_le_second_facteur_efface_l_enrolement_et_coupe_les_sessions()
    {
        var (usine, rh, _) = await PreparerAsync(Role.Administrateur);
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e =>
        {
            e.SecondFacteurSecret = [1, 2, 3]; e.SecondFacteurActif = true; e.EchecsSecondFacteur = 5;
            e.SecondFacteurDernierPas = 42; e.VersionJeton = 3;
        });

        var r = await rh.PostAsync($"api/employes/{cible.Id}/reinitialiser-second-facteur", UsineApi.Xml(Corps()));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var corps = await UsineApi.LireXmlAsync(r);
        Assert.Equal("false", UsineApi.Valeur(corps, "SecondFacteurActif"));
        Assert.Equal("false", UsineApi.Valeur(corps, "SecondFacteurBloque"));
        var e = await usine.BaseAsync(db => db.Employes.SingleAsync(x => x.Id == cible.Id));
        Assert.Null(e.SecondFacteurSecret);
        Assert.False(e.SecondFacteurActif);
        Assert.Equal(0, e.EchecsSecondFacteur);
        Assert.Null(e.SecondFacteurDernierPas);
        Assert.Equal(4, e.VersionJeton);
    }

    [Fact]
    public async Task Reinitialiser_le_second_facteur_respecte_les_regles_des_autres_actions()
    {
        var (usine, rh, moi) = await PreparerAsync();
        await using var _ = usine;
        var admin = await usine.AjouterEmployeAsync("admin", Role.Administrateur);

        var soiMeme = await rh.PostAsync($"api/employes/{moi.Id}/reinitialiser-second-facteur", UsineApi.Xml(Corps()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, soiMeme.StatusCode);
        Assert.Contains("propre compte", UsineApi.Valeur(await UsineApi.LireXmlAsync(soiMeme), "detail"));

        var surAdmin = await rh.PostAsync($"api/employes/{admin.Id}/reinitialiser-second-facteur", UsineApi.Xml(Corps()));
        Assert.Equal(HttpStatusCode.Forbidden, surAdmin.StatusCode);

        var introuvable = await rh.PostAsync($"api/employes/{Guid.NewGuid()}/reinitialiser-second-facteur", UsineApi.Xml(Corps()));
        Assert.Equal(HttpStatusCode.NotFound, introuvable.StatusCode);
    }

    // ---------- Séparation des tâches : ce que la RH ne fait pas seule ----------

    [Fact]
    public async Task La_rh_ne_reinitialise_pas_un_second_facteur()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("compta.01", Role.Comptable, e => { e.SecondFacteurSecret = [1, 2, 3]; e.SecondFacteurActif = true; });

        var r = await rh.PostAsync($"api/employes/{cible.Id}/reinitialiser-second-facteur", UsineApi.Xml(Corps()));

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        var e = await usine.BaseAsync(db => db.Employes.SingleAsync(x => x.Id == cible.Id));
        Assert.True(e.SecondFacteurActif); // enrôlement intact : la RH ne peut pas réenrôler le compte à son profit
        Assert.NotNull(e.SecondFacteurSecret);
    }

    [Fact]
    public async Task La_rh_ne_reinitialise_pas_le_mot_de_passe_d_un_compte_sans_second_facteur_l_administrateur_si()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        await usine.AjouterEmployeAsync("admin", Role.Administrateur);
        var admin = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "admin"));
        var neuf = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier); // jamais enrôlé
        var corps = $"<Reinitialisation><NouveauMotDePasse>Nouveau-provisoire-1</NouveauMotDePasse><Motif>{Motif}</Motif></Reinitialisation>";
        var hashAvant = neuf.MotDePasseHash;

        var parRh = await rh.PostAsync($"api/employes/{neuf.Id}/reinitialiser-mot-de-passe", UsineApi.Xml(corps));
        Assert.Equal(HttpStatusCode.Forbidden, parRh.StatusCode);
        Assert.Equal(hashAvant, (await usine.BaseAsync(db => db.Employes.SingleAsync(x => x.Id == neuf.Id))).MotDePasseHash);

        var parAdmin = await admin.PostAsync($"api/employes/{neuf.Id}/reinitialiser-mot-de-passe", UsineApi.Xml(corps));
        Assert.Equal(HttpStatusCode.OK, parAdmin.StatusCode);
    }

    [Fact]
    public async Task Seul_l_administrateur_cree_un_comptable_ou_attribue_ce_role()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        await usine.AjouterEmployeAsync("admin", Role.Administrateur);
        var admin = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "admin"));
        var guichetier = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var role = UsineApi.Xml("<ChangementRole><Role>Comptable</Role><Motif>Motif de test suffisamment long pour l'audit</Motif></ChangementRole>");

        Assert.Equal(HttpStatusCode.Forbidden, (await rh.PostAsync("api/employes", UsineApi.Xml(Creation("CPT-010", "compta.10", "Comptable")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await rh.PutAsync($"api/employes/{guichetier.Id}/role", role)).StatusCode);
        Assert.Equal(Role.Guichetier, (await usine.BaseAsync(db => db.Employes.SingleAsync(x => x.Id == guichetier.Id))).Role);
        Assert.False(await usine.BaseAsync(db => db.Employes.AnyAsync(x => x.Login == "compta.10")));

        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsync("api/employes", UsineApi.Xml(Creation("CPT-010", "compta.10", "Comptable")))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await admin.PutAsync($"api/employes/{guichetier.Id}/role", UsineApi.Xml("<ChangementRole><Role>Comptable</Role><Motif>Motif de test suffisamment long pour l'audit</Motif></ChangementRole>"))).StatusCode);
    }

    [Fact]
    public async Task Le_changement_de_role_note_le_motif_et_le_role_demande()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        var r = await rh.PutAsync($"api/employes/{cible.Id}/role",
            UsineApi.Xml($"<ChangementRole><Role>Conseiller</Role><Motif>{Motif}</Motif></ChangementRole>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var ligne = await usine.BaseAsync(db => db.JournauxAudit.SingleAsync(j => j.Action.EndsWith("/role")));
        Assert.Equal(Motif, ligne.Motif);
        Assert.EndsWith("(role=Conseiller)", ligne.Ressource);
    }

    // ---------- Règles existantes ----------

    [Fact]
    public async Task Regles_existantes_soi_meme_administrateur_et_dernier_administrateur()
    {
        await using var usine = new UsineApi();
        var admin = await usine.AjouterEmployeAsync("admin", Role.Administrateur);
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var client = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "admin"));
        var rh = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "rh.01"));

        var soiMeme = await client.PostAsync($"api/employes/{admin.Id}/desactiver", UsineApi.Xml(Corps()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, soiMeme.StatusCode);

        var parRh = await rh.PostAsync($"api/employes/{admin.Id}/desactiver", UsineApi.Xml(Corps()));
        Assert.Equal(HttpStatusCode.Forbidden, parRh.StatusCode);

    }

    /// <summary>
    /// « Dernier administrateur actif » : seul un administrateur actif peut agir sur un administrateur, donc
    /// la règle n'est atteignable que par soi-même, déjà refusé (422) : le dernier administrateur reste actif.
    /// </summary>
    [Fact]
    public async Task Le_dernier_administrateur_reste_actif()
    {
        await using var usine = new UsineApi();
        var admin = await usine.AjouterEmployeAsync("admin", Role.Administrateur);
        var client = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "admin"));

        var r = await client.PostAsync($"api/employes/{admin.Id}/desactiver", UsineApi.Xml(Corps()));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.True((await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Id == admin.Id))).Actif);
    }

    // ---------- Idempotence et doublons ----------

    [Fact]
    public async Task Deux_creations_avec_la_meme_cle_ne_creent_qu_un_employe()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cle = Guid.NewGuid();

        HttpRequestMessage Requete() => new(HttpMethod.Post, "api/employes")
        {
            Content = UsineApi.Xml(Creation("GCH-010", "guichet.10")),
            Headers = { { "Idempotency-Key", cle.ToString() } }
        };

        var premiere = await rh.SendAsync(Requete());
        var seconde = await rh.SendAsync(Requete());

        Assert.Equal(HttpStatusCode.Created, premiere.StatusCode);
        Assert.Equal(HttpStatusCode.OK, seconde.StatusCode);
        Assert.Equal(UsineApi.Valeur(await UsineApi.LireXmlAsync(premiere), "Id"), UsineApi.Valeur(await UsineApi.LireXmlAsync(seconde), "Id"));
        Assert.Equal(1, await usine.BaseAsync(db => db.Employes.CountAsync(e => e.Login == "guichet.10")));
        Assert.Equal(cle, (await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Login == "guichet.10"))).CleCreation);
    }

    [Fact]
    public async Task Creation_sans_cle_garde_le_comportement_actuel()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;

        var r = await rh.PostAsync("api/employes", UsineApi.Xml(Creation("GCH-010", "guichet.10")));

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.True((await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Login == "guichet.10"))).DoitChangerMotDePasse);
    }

    [Fact]
    public async Task Doublon_de_matricule_puis_de_login_en_409_avec_le_champ()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        var matricule = await rh.PostAsync("api/employes", UsineApi.Xml(Creation("M-guichet.01", "autre.login")));
        Assert.Equal(HttpStatusCode.Conflict, matricule.StatusCode);
        var xml = await UsineApi.LireXmlAsync(matricule);
        Assert.Equal("problem", xml.Name.LocalName);
        Assert.Equal("Matricule", UsineApi.Valeur(xml, "champ"));
        Assert.Contains("matricule", UsineApi.Valeur(xml, "detail"));

        var login = await rh.PostAsync("api/employes", UsineApi.Xml(Creation("NEUF-1", "guichet.01")));
        Assert.Equal(HttpStatusCode.Conflict, login.StatusCode);
        Assert.Equal("Login", UsineApi.Valeur(await UsineApi.LireXmlAsync(login), "champ"));
    }

    [Fact]
    public async Task La_meme_cle_avec_un_autre_employe_est_refusee()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cle = Guid.NewGuid().ToString();
        HttpRequestMessage Requete(string matricule, string login) => new(HttpMethod.Post, "api/employes")
        {
            Content = UsineApi.Xml(Creation(matricule, login)), Headers = { { "Idempotency-Key", cle } }
        };
        Assert.Equal(HttpStatusCode.Created, (await rh.SendAsync(Requete("GCH-010", "guichet.10"))).StatusCode);

        var autre = await rh.SendAsync(Requete("GCH-011", "guichet.11"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, autre.StatusCode);
        Assert.Equal("CleUtilisee", UsineApi.Valeur(await UsineApi.LireXmlAsync(autre), "code"));
    }

    [Fact]
    public async Task Un_role_absent_ou_un_login_ambigu_est_refuse()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var cible = await usine.AjouterEmployeAsync("conseil.01", Role.Conseiller);

        Assert.Equal(HttpStatusCode.BadRequest, (await rh.PostAsync("api/employes",
            UsineApi.Xml(Creation("GCH-010", "guichet.10").Replace("<Role>Guichetier</Role>", "")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rh.PutAsync($"api/employes/{cible.Id}/role", UsineApi.Xml($"<ChangementRole><Motif>{Motif}</Motif></ChangementRole>"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rh.PutAsync($"api/employes/{cible.Id}/role", UsineApi.Xml("<ChangementRole><Role>Guichetier</Role></ChangementRole>"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rh.PostAsync("api/employes", UsineApi.Xml(Creation("GCH-010", "x) (login=admin")))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await rh.PostAsync("api/employes", UsineApi.Xml(Creation("GCH-010", "GUICHET.01")))).StatusCode);
        Assert.Equal(Role.Conseiller, (await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Id == cible.Id))).Role);
    }

    // ---------- Journal ----------

    [Fact]
    public async Task Journal_de_l_employe_actions_des_autres_et_connexions_les_plus_recentes_d_abord()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var autre = await usine.AjouterEmployeAsync("guichet.02", Role.Guichetier);
        await rh.PostAsync($"api/employes/{cible.Id}/desactiver", UsineApi.Xml(Corps()));
        await rh.PostAsync($"api/employes/{autre.Id}/desactiver", UsineApi.Xml(Corps()));
        await rh.PostAsync($"api/employes/{cible.Id}/reactiver", UsineApi.Xml(Corps("Retour de congé validé par la direction")));
        await rh.GetAsync($"api/employes/{cible.Id}"); // une lecture ne fait pas partie du journal du compte
        await ConnexionTests.JetonAsync(usine, "guichet.01");

        var r = await rh.GetAsync($"api/employes/{cible.Id}/journal");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var entrees = (await UsineApi.LireXmlAsync(r)).Elements().ToList();
        Assert.All(entrees, e => Assert.DoesNotContain(autre.Id.ToString(), UsineApi.Valeur(e, "Action")));
        Assert.DoesNotContain(entrees, e => UsineApi.Valeur(e, "Action")!.StartsWith("GET"));
        var actions = entrees.Select(e => UsineApi.Valeur(e, "Action")!).ToList();
        Assert.Contains(actions, a => a.Contains("api/auth/"));
        var desactivation = entrees.Single(e => UsineApi.Valeur(e, "Action")!.Contains("desactiver"));
        Assert.Equal("rh.01", UsineApi.Valeur(desactivation, "Auteur"));
        Assert.Equal(Motif, UsineApi.Valeur(desactivation, "Motif"));
        Assert.Equal("200", UsineApi.Valeur(desactivation, "Resultat"));
        var dates = entrees.Select(e => DateTime.Parse(UsineApi.Valeur(e, "Horodatage")!)).ToList();
        Assert.Equal(dates.OrderByDescending(d => d), dates);
    }

    [Fact]
    public async Task Journal_de_l_employe_cree_contient_sa_creation_avec_son_auteur()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cree = await rh.PostAsync("api/employes", UsineApi.Xml(Creation("GCH-010", "guichet.10")));
        var autre = await rh.PostAsync("api/employes", UsineApi.Xml(Creation("GCH-011", "guichet.11")));
        Assert.Equal(HttpStatusCode.Created, autre.StatusCode);
        var id = UsineApi.Valeur(await UsineApi.LireXmlAsync(cree), "Id");

        var entrees = (await UsineApi.LireXmlAsync(await rh.GetAsync($"api/employes/{id}/journal"))).Elements().ToList();

        var creation = Assert.Single(entrees, e => UsineApi.Valeur(e, "Action") == "POST api/employes");
        Assert.Equal("rh.01", UsineApi.Valeur(creation, "Auteur"));
        Assert.Equal("201", UsineApi.Valeur(creation, "Resultat"));
        // Le mot de passe provisoire n'apparaît nulle part dans l'audit.
        var audit = await usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().ToListAsync());
        Assert.DoesNotContain(audit, j => j.Ressource.Contains("Provisoire-2026-xyz") || (j.Motif ?? "").Contains("Provisoire-2026-xyz"));
    }

    [Fact]
    public async Task Journal_limite_a_50_entrees_et_404_si_employe_inconnu()
    {
        var (usine, rh, _) = await PreparerAsync();
        await using var _ = usine;
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        await usine.BaseAsync(async db =>
        {
            for (var i = 0; i < 60; i++)
                db.JournauxAudit.Add(new JournalAudit { Action = "POST api/employes/{id:guid}/desactiver", Ressource = $"/api/employes/{cible.Id}/desactiver", Resultat = "200" });
            await db.SaveChangesAsync();
            return 0;
        });

        var r = await rh.GetAsync($"api/employes/{cible.Id}/journal");
        Assert.Equal(50, (await UsineApi.LireXmlAsync(r)).Elements().Count());
        Assert.Equal("inconnu", UsineApi.Valeur((await UsineApi.LireXmlAsync(r)).Elements().First(), "Auteur"));

        Assert.Equal(HttpStatusCode.NotFound, (await rh.GetAsync($"api/employes/{Guid.NewGuid()}/journal")).StatusCode);
    }
}
