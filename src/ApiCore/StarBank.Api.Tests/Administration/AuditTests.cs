using System.Net;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Audit;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Audit;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Administration;

public class AuditTests
{
    private static async Task<(UsineApi Usine, string Jeton, Employe Admin)> AdministrateurAsync()
    {
        var usine = new UsineApi();
        var admin = await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        return (usine, await usine.ConnexionCompleteAsync("admin.01"), admin);
    }

    private static async Task<XElement> JournalAsync(UsineApi usine, string jeton, string requete = "")
    {
        var r = await usine.ClientXml(jeton).GetAsync("api/audit" + requete);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await UsineApi.LireXmlAsync(r);
    }

    // ---------- Classement des routes ----------

    [Fact]
    public async Task Toutes_les_routes_de_l_api_ont_un_libelle()
    {
        await using var usine = new UsineApi();
        var sansLibelle = usine.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(m => $"{m} {e.RoutePattern.RawText}"))
            .Where(a => !ClassementAudit.Connue(a))
            .ToList();

        Assert.True(sansLibelle.Count == 0, "Routes sans libellé : " + string.Join(" ; ", sansLibelle));
    }

    [Fact]
    public void Une_route_inconnue_garde_son_action_comme_libelle()
    {
        Assert.Equal("GET api/inconnue", ClassementAudit.Libelle("GET api/inconnue"));
        Assert.False(ClassementAudit.Sensible("GET api/inconnue", "200"));
    }

    [Theory]
    [InlineData("POST api/transactions/{id:guid}/valider", "200", true)]
    [InlineData("POST api/employes/{id:guid}/reinitialiser-second-facteur", "200", true)]
    [InlineData("GET api/admin/audit/export", "200", true)]
    [InlineData("POST api/transactions", "200", false)]
    [InlineData("POST api/transactions", "403", true)]
    [InlineData("GET api/clients", "429", true)]
    [InlineData("POST api/auth/connexion", "401", true)]
    [InlineData("POST api/auth/connexion", "200", false)]
    [InlineData("POST api/auth/second-facteur", "401", true)]
    [InlineData("POST api/auth/second-facteur", "200", false)]
    [InlineData("PUT api/clients/{id:guid}/piece", "200", true)]
    [InlineData("GET api/clients", "404", false)]
    public void Le_caractere_sensible_suit_la_route_et_le_resultat(string action, string resultat, bool attendu) =>
        Assert.Equal(attendu, ClassementAudit.Sensible(action, resultat));

    [Fact]
    public void Le_remplissage_de_la_migration_reprend_le_classement_de_l_api()
    {
        var sql = new StarBank.Infrastructure.Persistence.Migrations.Administration().UpOperations
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>()
            .Select(o => o.Sql).Single(t => t.Contains("\"Sensible\" = ", StringComparison.Ordinal));
        var listee = System.Text.RegularExpressions.Regex.Matches(sql.Split(" OR ")[0], "'([^']+)'").Select(m => m.Groups[1].Value);

        // La migration Administration remplit l'historique : les routes devenues sensibles depuis n'y figurent pas.
        string[] ajoutees =
        [
            "PUT api/clients/{id:guid}/coordonnees", "POST api/clients/{id:guid}/acces-en-ligne/gel",
            "POST api/clients/{id:guid}/acces-en-ligne/reactivation", "POST api/clients/{id:guid}/acces-en-ligne/nouveau-code",
            "POST api/demandes-acces/{id:guid}/activation", "POST api/demandes-acces/{id:guid}/refus",
            "PUT api/clients/{id:guid}", "POST api/auth/choix-mot-de-passe",
            "POST api/employes/{id:guid}/lien-mot-de-passe", "PUT api/employes/{id:guid}/courriel",
            "POST api/controle/caisses/{id:guid}/explication", "POST api/controle/caisses/{id:guid}/cloture",
            "POST api/admin/portefeuilles/transfert", "POST api/ouvertures/{id:guid}/refus"
        ];
        Assert.Equal(ClassementAudit.ActionsSensibles.Except(ajoutees).Order(), listee.Order());
        Assert.All(ajoutees, a => Assert.True(ClassementAudit.Sensible(a, "200")));
        Assert.Contains("'403', '429'", sql);
        Assert.Contains($"'{ClassementAudit.ActionConnexion}', '{ClassementAudit.ActionSecondFacteur}'", sql);
    }

    // ---------- Remplissage par le middleware ----------

    [Fact]
    public async Task Le_middleware_enregistre_libelle_sensible_et_recherche()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _ = usine;

        await usine.ClientXml(jeton).GetAsync("api/admin/statistiques");
        await usine.ClientXml(jeton).GetAsync("api/inconnue");
        await usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml("<Connexion><Login>Élodie</Login><MotDePasse>faux-mot-de-passe</MotDePasse></Connexion>"));

        var lignes = await usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().ToListAsync());
        var stats = lignes.Single(j => j.Action == "GET api/admin/statistiques");
        Assert.Equal("Statistiques d'administration", stats.Libelle);
        Assert.False(stats.Sensible);
        Assert.Contains("admin.01", stats.Recherche);
        Assert.Contains("statistiques d'administration", stats.Recherche);
        Assert.Equal(stats.Recherche, Texte.PourRecherche(stats.Recherche));

        var inconnue = lignes.Single(j => j.Ressource == "/api/inconnue");
        Assert.Equal(inconnue.Action, inconnue.Libelle);

        var echec = lignes.Single(j => j.Action == "POST api/auth/connexion" && j.Resultat == "401");
        Assert.Equal("Connexion", echec.Libelle);
        Assert.True(echec.Sensible);
        Assert.Contains("elodie", echec.Recherche); // login sans accent ni majuscule
    }

    [Fact]
    public async Task Un_refus_403_est_sensible_quelle_que_soit_la_route()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var jeton = await usine.ConnexionCompleteAsync("guichet.01");

        var r = await usine.ClientXml(jeton).GetAsync("api/admin/statistiques");

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        var ligne = (await usine.BaseAsync(db => db.JournauxAudit.ToListAsync())).Single(j => j.Resultat == "403");
        Assert.Equal("Statistiques d'administration", ligne.Libelle);
        Assert.True(ligne.Sensible);
    }

    // ---------- Filtres ----------

    [Fact]
    public async Task Le_filtre_q_ignore_accents_et_casse_et_cherche_dans_tous_les_champs()
    {
        var (usine, jeton, _) = await AdministrateurAsync();
        await using var _u = usine;
        await usine.AjouterAuditAsync("POST api/employes/{id:guid}/desactiver", "200", "Désactivation d'un employé", true);
        await usine.AjouterAuditAsync("GET api/clients", "200", "Liste des clients", false, adresseIp: "10.10.30.77");
        await usine.AjouterAuditAsync("GET api/comptes/{id:guid}", "200", "Consultation d'un compte", false,
            recherche: "marie-helene.dupont get api/comptes consultation d'un compte");

        Assert.Single((await JournalAsync(usine, jeton, "?q=desactivation")).Elements("EntreeAudit"));
        Assert.Single((await JournalAsync(usine, jeton, "?q=D%C3%89SACTIVATION")).Elements("EntreeAudit"));
        Assert.Single((await JournalAsync(usine, jeton, "?q=10.10.30.77")).Elements("EntreeAudit"));
        Assert.Single((await JournalAsync(usine, jeton, "?q=Marie-H%C3%A9l%C3%A8ne")).Elements("EntreeAudit"));
        Assert.Empty((await JournalAsync(usine, jeton, "?q=introuvable")).Elements("EntreeAudit"));
        // La recherche porte aussi sur ce que le middleware a inscrit pour la requête d'audit elle-même (login admin.01).
        Assert.NotEmpty((await JournalAsync(usine, jeton, "?q=admin.01")).Elements("EntreeAudit"));
    }

    [Fact]
    public async Task Les_filtres_sensible_et_famille_refus_se_combinent_avec_les_filtres_existants()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        await usine.AjouterAuditAsync("POST api/transactions/{id:guid}/valider", "200", "Validation d'une transaction", true);
        await usine.AjouterAuditAsync("POST api/transactions", "403", "Saisie d'une opération", true);
        await usine.AjouterAuditAsync("GET api/clients/{id:guid}", "404", "Consultation d'une fiche client", false);
        await usine.AjouterAuditAsync("GET api/clients", "500", "Liste des clients", false);
        await usine.AjouterAuditAsync("GET api/clients", "200", "Liste des clients", false, employeId: admin.Id);

        var sensibles = await JournalAsync(usine, jeton, "?sensible=true");
        Assert.All(sensibles.Elements("EntreeAudit"), e => Assert.Equal("true", e.Element("Sensible")!.Value));
        Assert.Equal(2, sensibles.Elements("EntreeAudit").Count(e => e.Element("Libelle")!.Value is "Validation d'une transaction" or "Saisie d'une opération"));

        var refus = await JournalAsync(usine, jeton, "?famille=refus");
        Assert.All(refus.Elements("EntreeAudit"), e => Assert.Matches("^[45]", e.Element("Resultat")!.Value));
        Assert.Equal(3, refus.Elements("EntreeAudit").Count(e => e.Element("Resultat")!.Value is "403" or "404" or "500"));

        var combine = await JournalAsync(usine, jeton, "?famille=refus&sensible=true&q=saisie");
        var seule = Assert.Single(combine.Elements("EntreeAudit"));
        Assert.Equal("403", seule.Element("Resultat")!.Value);

        var parResultat = await JournalAsync(usine, jeton, "?resultat=404");
        Assert.Single(parResultat.Elements("EntreeAudit"));
        var parEmploye = await JournalAsync(usine, jeton, $"?employeId={admin.Id}&q=liste");
        Assert.Single(parEmploye.Elements("EntreeAudit"));
        Assert.Equal("Liste des clients", parEmploye.Element("EntreeAudit")!.Element("Libelle")!.Value);
    }

    [Fact]
    public async Task Le_resume_ne_suit_que_la_periode()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var jour = usine.Horloge.GetUtcNow().UtcDateTime.Date.AddDays(-30).AddHours(10);
        var autre = await usine.AjouterEmployeAsync("rh.01", Role.RH);
        // Dans la période : 4 événements, 2 sensibles, 2 refusés, 2 employés distincts.
        await usine.AjouterAuditAsync("POST api/comptes/{id:guid}/bloquer", "200", "Blocage d'un compte", true, jour, admin.Id);
        await usine.AjouterAuditAsync("POST api/transactions", "403", "Saisie d'une opération", true, jour.AddMinutes(1), autre.Id);
        await usine.AjouterAuditAsync("GET api/clients", "500", "Liste des clients", false, jour.AddMinutes(2), autre.Id);
        await usine.AjouterAuditAsync("GET api/clients", "200", "Liste des clients", false, jour.AddMinutes(3));
        // Hors période.
        await usine.AjouterAuditAsync("GET api/clients", "403", "Liste des clients", true, jour.AddDays(5), admin.Id);

        var depuis = Uri.EscapeDataString(jour.AddHours(-1).ToString("o"));
        var jusqua = Uri.EscapeDataString(jour.AddHours(1).ToString("o"));

        // Le résumé ignore les autres filtres : q et sensible réduisent la liste mais pas les totaux.
        var reponse = await JournalAsync(usine, jeton, $"?depuis={depuis}&jusqua={jusqua}&q=blocage&sensible=true");

        Assert.Equal("1", reponse.Element("Total")!.Value);
        var resume = reponse.Element("Resume")!;
        Assert.Equal("4", resume.Element("Evenements")!.Value);
        Assert.Equal("2", resume.Element("Sensibles")!.Value);
        Assert.Equal("2", resume.Element("Refuses")!.Value);
        Assert.Equal("2", resume.Element("Employes")!.Value);
    }

    [Fact]
    public async Task La_taille_de_page_va_jusqu_a_500_et_pas_au_dela()
    {
        var (usine, jeton, _) = await AdministrateurAsync();
        await using var _u = usine;

        Assert.Equal("500", (await JournalAsync(usine, jeton, "?taille=1000")).Element("Taille")!.Value);
        Assert.Equal("300", (await JournalAsync(usine, jeton, "?taille=300")).Element("Taille")!.Value);
    }

    [Fact]
    public async Task Les_entrees_gardent_leurs_elements_et_ajoutent_libelle_et_sensible()
    {
        var (usine, jeton, _) = await AdministrateurAsync();
        await using var _u = usine;

        var racine = await JournalAsync(usine, jeton);

        Assert.Equal("JournalAudit", racine.Name.LocalName);
        var entree = racine.Elements("EntreeAudit").First();
        foreach (var nom in new[] { "Id", "Horodatage", "Action", "Ressource", "AdresseIp", "Resultat", "Libelle", "Sensible" })
            Assert.NotNull(entree.Element(nom));
        foreach (var nom in new[] { "Total", "Page", "Taille", "Resume" })
            Assert.NotNull(racine.Element(nom));
    }

    // ---------- Export signé ----------

    [Fact]
    public async Task Un_export_recent_porte_libelle_et_sensible_et_se_verifie()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var maintenant = usine.Horloge.GetUtcNow().UtcDateTime;
        await usine.AjouterAuditAsync("POST api/comptes/{id:guid}/bloquer", "200", "Blocage d'un compte", true, maintenant.AddHours(-1), admin.Id);
        var depuis = Uri.EscapeDataString(maintenant.AddDays(-1).ToString("o"));

        var export = await usine.ClientXml(jeton).GetAsync($"api/admin/audit/export?depuis={depuis}");
        var fichier = await export.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        var xml = XElement.Parse(fichier);
        var entree = xml.Elements("EntreeAudit").Single(e => e.Element("Action")!.Value == "POST api/comptes/{id:guid}/bloquer");
        Assert.Equal("Blocage d'un compte", entree.Element("Libelle")!.Value);
        Assert.Equal("true", entree.Element("Sensible")!.Value);

        var verdict = await VerifierAsync(usine, jeton, fichier);
        Assert.Equal("true", verdict.Element("Authentique")!.Value);

        // Modifier un libellé ou un caractère sensible casse l'empreinte.
        var altere = fichier.Replace("<Sensible>true</Sensible>", "<Sensible>false</Sensible>");
        Assert.Equal("false", (await VerifierAsync(usine, jeton, altere)).Element("ContenuIntact")!.Value);
    }

    /// <summary>Export de la veille à maintenant, avec une entrée sensible.</summary>
    private static async Task<string> ExporterAsync(UsineApi usine, string jeton, Employe admin)
    {
        var maintenant = usine.Horloge.GetUtcNow().UtcDateTime;
        await usine.AjouterAuditAsync("POST api/comptes/{id:guid}/bloquer", "200", "Blocage d'un compte", true, maintenant.AddHours(-1), admin.Id);
        var depuis = Uri.EscapeDataString(maintenant.AddDays(-1).ToString("o"));
        var export = await usine.ClientXml(jeton).GetAsync($"api/admin/audit/export?depuis={depuis}");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        return await export.Content.ReadAsStringAsync();
    }

    /// <summary>Recalcule l'empreinte d'un fichier d'export comme le ferait celui qui le modifie (clé donnée, ou SHA-256 sans clé).</summary>
    private static string Empreinte(XElement fichier, byte[]? cle)
    {
        using var e = new EmpreinteExport(cle);
        e.AjouterEnTete(fichier.Attribute("Version")?.Value, fichier.Attribute("Depuis")!.Value, fichier.Attribute("Jusqua")!.Value,
            fichier.Attribute("Filtres")?.Value, fichier.Attribute("GenereLe")!.Value, fichier.Attribute("GenerePar")!.Value);
        var entrees = fichier.Elements("EntreeAudit").ToList();
        foreach (var x in entrees)
        {
            string? V(string n) => x.Element(n)?.Value;
            e.AjouterEntree(V("Id")!, V("Horodatage")!, V("EmployeId"), V("Login"), V("Action")!, V("Ressource")!,
                V("AdresseIp")!, V("Resultat")!, V("Libelle"), V("Sensible"));
        }
        return e.Finaliser(entrees.Count);
    }

    [Fact]
    public async Task L_export_porte_une_empreinte_hmac_que_seule_la_cle_de_l_api_permet_de_calculer()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;

        var fichier = XElement.Parse(await ExporterAsync(usine, jeton, admin));

        var empreinte = fichier.Element("Empreinte")!;
        Assert.Equal(EmpreinteExport.AlgorithmeHmac, empreinte.Attribute("Algorithme")!.Value);
        Assert.Equal(Empreinte(fichier, UsineApi.CleEmpreinteAudit), empreinte.Value);
        Assert.NotEqual(Empreinte(fichier, cle: null), empreinte.Value);
        var trace = await usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().SingleAsync(j => j.Action == "GET api/admin/audit/export"));
        Assert.Contains("hmac=" + empreinte.Value, trace.Ressource);

        var verdict = await VerifierAsync(usine, jeton, fichier.ToString());
        Assert.Equal("true", verdict.Element("Authentique")!.Value);
        Assert.Equal(EmpreinteExport.AlgorithmeHmac, verdict.Element("Algorithme")!.Value);
    }

    [Theory]
    [InlineData("GenerePar", "admin.99")]
    [InlineData("GenerePar", null)]
    [InlineData("GenereLe", "2020-01-01T00:00:00.0000000Z")]
    [InlineData("Version", null)] // se faire passer pour un ancien export
    public async Task L_auteur_et_la_date_de_l_export_ne_peuvent_pas_etre_changes(string attribut, string? valeur)
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var fichier = XElement.Parse(await ExporterAsync(usine, jeton, admin));
        Assert.Equal(admin.Login, fichier.Attribute("GenerePar")!.Value);

        fichier.SetAttributeValue(attribut, valeur);
        if (attribut == "Version") fichier.SetAttributeValue("GenerePar", "admin.99");

        var verdict = await VerifierAsync(usine, jeton, fichier.ToString());
        Assert.Equal("false", verdict.Element("Authentique")!.Value);
        Assert.Equal("false", verdict.Element("ContenuIntact")!.Value);
    }

    [Fact]
    public async Task Un_export_hmac_d_avant_la_version_2_se_verifie_toujours()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var fichier = XElement.Parse(await ExporterAsync(usine, jeton, admin));
        fichier.SetAttributeValue("Version", null);
        fichier.Element("Empreinte")!.Value = Empreinte(fichier, UsineApi.CleEmpreinteAudit); // ce que l'API écrivait alors

        var verdict = await VerifierAsync(usine, jeton, fichier.ToString());
        Assert.Equal("true", verdict.Element("Authentique")!.Value);
        Assert.Equal("true", verdict.Element("ContenuIntact")!.Value);
    }

    [Fact]
    public async Task Un_export_de_version_inconnue_est_refuse()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var fichier = XElement.Parse(await ExporterAsync(usine, jeton, admin));
        fichier.SetAttributeValue("Version", "3");

        var r = await usine.ClientXml(jeton).PostAsync("api/admin/audit/export/verifier",
            new StringContent(fichier.ToString(), Encoding.UTF8, "application/xml"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
    }

    [Fact]
    public async Task Un_export_modifie_puis_re_empreinte_sans_la_cle_n_est_pas_authentique()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var fichier = XElement.Parse(await ExporterAsync(usine, jeton, admin));

        fichier.Elements("EntreeAudit").First(e => e.Element("Sensible")!.Value == "true").Element("Resultat")!.Value = "403";
        var autreCle = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        fichier.Element("Empreinte")!.Value = Empreinte(fichier, autreCle);

        var verdict = await VerifierAsync(usine, jeton, fichier.ToString());
        Assert.Equal("false", verdict.Element("Authentique")!.Value);
        Assert.Equal("false", verdict.Element("ContenuIntact")!.Value);
        Assert.Equal("false", verdict.Element("EnregistreAuJournal")!.Value);
    }

    [Fact]
    public async Task Un_export_dont_la_trace_a_disparu_du_journal_reste_authentique_et_le_signale()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var fichier = await ExporterAsync(usine, jeton, admin);
        await usine.BaseAsync(async db =>
        {
            db.JournauxAudit.Remove(await db.JournauxAudit.SingleAsync(j => j.Action == "GET api/admin/audit/export"));
            return await db.SaveChangesAsync();
        });

        var verdict = await VerifierAsync(usine, jeton, fichier);

        Assert.Equal("true", verdict.Element("Authentique")!.Value);
        Assert.Equal("false", verdict.Element("EnregistreAuJournal")!.Value);
        Assert.Contains("le journal a pu être modifié", verdict.Element("Verdict")!.Value);
    }

    [Fact]
    public async Task L_export_applique_les_memes_filtres_que_le_journal_et_reste_verifiable()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var maintenant = usine.Horloge.GetUtcNow().UtcDateTime;
        await usine.AjouterAuditAsync("POST api/comptes/{id:guid}/bloquer", "200", "Blocage d'un compte", true, maintenant.AddHours(-2), admin.Id);
        await usine.AjouterAuditAsync("GET api/clients", "200", "Liste des clients", false, maintenant.AddHours(-1), admin.Id);
        await usine.AjouterAuditAsync("GET api/clients", "403", "Liste des clients", false, maintenant.AddMinutes(-30), admin.Id);
        var depuis = Uri.EscapeDataString(maintenant.AddDays(-1).ToString("o"));

        async Task<(string Fichier, int Entrees)> ExporterAsync(string filtres)
        {
            var r = await usine.ClientXml(jeton).GetAsync($"api/admin/audit/export?depuis={depuis}{filtres}");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var fichier = await r.Content.ReadAsStringAsync();
            return (fichier, XElement.Parse(fichier).Elements("EntreeAudit").Count());
        }

        var (sensibles, nbSensibles) = await ExporterAsync("&sensible=true");
        var (refus, nbRefus) = await ExporterAsync("&famille=refus");
        var (texte, nbTexte) = await ExporterAsync("&q=bloquer");

        Assert.Equal(1, nbSensibles);
        Assert.Equal(1, nbRefus);
        Assert.Equal(1, nbTexte);
        Assert.Contains("Blocage d'un compte", sensibles);
        foreach (var fichier in new[] { sensibles, refus, texte })
            Assert.Equal("true", (await VerifierAsync(usine, jeton, fichier)).Element("Authentique")!.Value);

        // Les filtres sont déclarés dans le fichier et rendus par la vérification.
        Assert.Equal("sensible=true", XElement.Parse(sensibles).Attribute("Filtres")?.Value);
        Assert.Equal("famille=refus", XElement.Parse(refus).Attribute("Filtres")?.Value);
        Assert.Equal("q=bloquer", (await VerifierAsync(usine, jeton, texte)).Element("Filtres")?.Value);

        // Un export complet n'a pas d'attribut Filtres.
        var (complet, _) = await ExporterAsync("");
        Assert.Null(XElement.Parse(complet).Attribute("Filtres"));
        Assert.Null((await VerifierAsync(usine, jeton, complet)).Element("Filtres"));
    }

    [Fact]
    public async Task Un_export_filtre_ne_peut_pas_passer_pour_un_export_complet()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var maintenant = usine.Horloge.GetUtcNow().UtcDateTime;
        await usine.AjouterAuditAsync("POST api/comptes/{id:guid}/bloquer", "200", "Blocage d'un compte", true, maintenant.AddHours(-2), admin.Id);
        var depuis = Uri.EscapeDataString(maintenant.AddDays(-1).ToString("o"));
        var r = await usine.ClientXml(jeton).GetAsync($"api/admin/audit/export?depuis={depuis}&sensible=true");
        var document = XElement.Parse(await r.Content.ReadAsStringAsync());

        document.Attribute("Filtres")!.Remove();
        var verification = await VerifierAsync(usine, jeton, document.ToString());
        Assert.Equal("false", verification.Element("Authentique")!.Value);
        Assert.Equal("false", verification.Element("ContenuIntact")!.Value);
    }

    [Fact]
    public async Task Les_filtres_d_export_inconnus_ou_trop_longs_sont_refuses()
    {
        var (usine, jeton, _) = await AdministrateurAsync();
        await using var _u = usine;
        var depuis = Uri.EscapeDataString(usine.Horloge.GetUtcNow().UtcDateTime.AddDays(-1).ToString("o"));
        var r = await usine.ClientXml(jeton).GetAsync($"api/admin/audit/export?depuis={depuis}&famille=inconnue");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);

        var long_ = await usine.ClientXml(jeton).GetAsync($"api/admin/audit/export?depuis={depuis}&q={new string('a', 201)}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, long_.StatusCode);
    }

    [Fact]
    public async Task Un_export_produit_avant_le_lot_se_verifie_toujours()
    {
        var (usine, jeton, admin) = await AdministrateurAsync();
        await using var _u = usine;
        var depuis = "2026-12-01T00:00:00.0000000Z";
        var jusqua = "2026-12-10T00:00:00.0000000Z";
        var idEntree = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var idAdmin = admin.Id.ToString();
        const string action = "POST api/employes/{id:guid}/desactiver";

        // Empreinte calculée selon le format d'alors : huit champs par entrée, ni Libelle ni Sensible.
        string empreinte;
        using (var e = new EmpreinteExport())
        {
            e.AjouterEnTete(depuis, jusqua);
            e.AjouterEntree(idEntree.ToString(), "2026-12-05T09:30:00.0000000Z", idAdmin, "admin.01",
                action, "/api/employes/x/desactiver", "10.10.30.5", "200");
            empreinte = e.Finaliser(1);
        }
        // Le journal a gardé la trace de cet export (c'est elle qui fait foi).
        await usine.AjouterAuditAsync("GET api/admin/audit/export", "200", "GET api/admin/audit/export", true,
            new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc), admin.Id, $"/api/admin/audit/export (sha256={empreinte})");

        var ancien = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <ExportAudit Depuis="{depuis}" Jusqua="{jusqua}" GenereLe="2026-12-10T08:00:00.0000000Z" GenerePar="admin.01">
              <EntreeAudit>
                <Id>{idEntree}</Id>
                <Horodatage>2026-12-05T09:30:00.0000000Z</Horodatage>
                <EmployeId>{idAdmin}</EmployeId>
                <Login>admin.01</Login>
                <Action>{action}</Action>
                <Ressource>/api/employes/x/desactiver</Ressource>
                <AdresseIp>10.10.30.5</AdresseIp>
                <Resultat>200</Resultat>
              </EntreeAudit>
              <NombreEntrees>1</NombreEntrees>
              <Empreinte Algorithme="SHA-256">{empreinte}</Empreinte>
            </ExportAudit>
            """;

        var verdict = await VerifierAsync(usine, jeton, ancien);

        Assert.Equal("true", verdict.Element("Authentique")!.Value);
        Assert.Equal("true", verdict.Element("ContenuIntact")!.Value);
        Assert.Equal("true", verdict.Element("EnregistreAuJournal")!.Value);
        Assert.Equal("1", verdict.Element("NombreEntrees")!.Value);

        // Et un ancien export modifié reste détecté.
        var altere = ancien.Replace("<Resultat>200</Resultat>", "<Resultat>403</Resultat>");
        var verdictAltere = await VerifierAsync(usine, jeton, altere);
        Assert.Equal("false", verdictAltere.Element("Authentique")!.Value);
        Assert.Equal("false", verdictAltere.Element("ContenuIntact")!.Value);
    }

    [Fact]
    public void L_empreinte_a_huit_champs_reste_celle_du_format_d_origine()
    {
        // Forme canonique recalculée à la main (« longueur:valeur » par champ, une ligne par bloc), sans EmpreinteExport :
        // une modification de la classe qui changerait l'empreinte d'un ancien export serait détectée ici.
        static string Ligne(params string[] champs) => string.Concat(champs.Select(c => $"{c.Length}:{c}")) + "\n";
        var attendu = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(
            Ligne("ExportAudit", "d", "j")
            + Ligne("id", "h", "", "", "POST api/x", "/api/x", "10.0.0.1", "200")
            + Ligne("1"))));

        using var e = new EmpreinteExport();
        e.AjouterEnTete("d", "j");
        e.AjouterEntree("id", "h", null, null, "POST api/x", "/api/x", "10.0.0.1", "200");
        Assert.Equal(attendu, e.Finaliser(1));
    }

    [Fact]
    public async Task L_horodatage_du_journal_suit_l_horloge_de_l_api()
    {
        var (usine, jeton, _) = await AdministrateurAsync();
        await using var _u = usine;
        usine.Horloge.Avancer(TimeSpan.FromMinutes(30)); // loin de l'heure système, avant l'expiration du jeton
        var attendu = usine.Horloge.GetUtcNow().UtcDateTime;

        await usine.ClientXml(jeton).GetAsync("api/admin/parametres");

        var ligne = await usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().SingleAsync(j => j.Action == "GET api/admin/parametres"));
        Assert.Equal(attendu, ligne.Horodatage);
    }

    private static async Task<XElement> VerifierAsync(UsineApi usine, string jeton, string fichier)
    {
        var r = await usine.ClientXml(jeton).PostAsync("api/admin/audit/export/verifier",
            new StringContent(fichier, Encoding.UTF8, "application/xml"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await UsineApi.LireXmlAsync(r);
    }
}
