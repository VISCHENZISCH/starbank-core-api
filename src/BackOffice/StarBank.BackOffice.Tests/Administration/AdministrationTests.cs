using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace StarBank.BackOffice.Tests.Administration;

public class AdministrationTests
{
    private static async Task<string> PageAsync(UsineBackOffice u, string url)
    {
        var r = await u.Client(RolesApi.Administrateur).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/Administration/TableauDeBord")]
    [InlineData("/Administration/Journal")]
    [InlineData("/Administration/Journal?periode=30j&filtre=sensibles&q=valid")]
    [InlineData("/Administration/Postes")]
    [InlineData("/Administration/Parametres")]
    public async Task Pages_affichees_sans_style_en_ligne(string url)
    {
        await using var u = new UsineBackOffice();
        Assert.DoesNotContain(" style=\"", await PageAsync(u, url));
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Comptable)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(role).GetAsync("/Administration/Journal");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/AccesRefuse", r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Tableau_de_bord_montre_sessions_et_statistiques()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u, "/Administration/TableauDeBord");
        Assert.Contains("Sessions ouvertes", html);
        Assert.Contains("EMPLOYÉS ACTIFS", html);
    }

    [Theory]
    [InlineData("/Administration/TableauDeBord")]
    [InlineData("/Administration/Journal")]
    [InlineData("/Administration/Parametres")]
    public async Task Panne_de_l_api_bandeau_d_erreur(string url)
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        Assert.Contains("Référence", await PageAsync(u, url));
    }

    [Fact]
    public async Task Journal_vide_message_dedie()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "vide";
        Assert.Contains("Aucune entrée", await PageAsync(u, "/Administration/Journal"));
    }

    [Fact]
    public async Task Journal_fragment_htmx_sans_gabarit()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur);
        c.DefaultRequestHeaders.Add("HX-Request", "true");
        var html = await (await c.GetAsync("/Administration/Journal?filtre=refus")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("<html", html);
        Assert.Contains("hx-swap-oob", html);
    }

    [Fact]
    public async Task Export_csv_avec_bom_et_entetes()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Administrateur).GetAsync("/Administration/Journal?handler=Csv&periode=30j");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("text/csv", r.Content.Headers.ContentType!.ToString());
        var octets = await r.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, octets[..3]);
        Assert.StartsWith("Date;Employé;Action", Encoding.UTF8.GetString(octets[3..]));
    }

    [Fact]
    public async Task Export_csv_interdit_aux_autres_roles()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Comptable).GetAsync("/Administration/Journal?handler=Csv");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
    }

    [Fact]
    public async Task Api_factice_filtre_sensibles_et_pagine()
    {
        var api = new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var tous = await api.RechercherAuditAsync(new(PeriodeAudit.TrenteJours, FiltreAudit.Tous, null, 1, 20), CancellationToken.None);
        var sens = await api.RechercherAuditAsync(new(PeriodeAudit.TrenteJours, FiltreAudit.Sensibles, null, 1, 20), CancellationToken.None);
        Assert.True(tous.Total > sens.Total && sens.Total > 0);
        Assert.Equal(20, tous.Entrees.Count);
        Assert.All(sens.Entrees, e => Assert.True(e.Sensible));
    }

    [Fact]
    public async Task Api_factice_fournit_libelles_et_sensibles()
    {
        var api = new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var page = await api.RechercherAuditAsync(new(PeriodeAudit.TrenteJours, FiltreAudit.Tous, null, 1, 500), CancellationToken.None);
        Assert.All(page.Entrees, e => Assert.False(string.IsNullOrWhiteSpace(e.Libelle)));
        var validation = page.Entrees.First(e => e.Action == "POST api/transactions/{id:guid}/valider");
        Assert.Equal(("Validation d'une transaction", true), (validation.Libelle, validation.Sensible));
        var saisie = page.Entrees.First(e => e.Action == "POST api/transactions" && e.Resultat == "201");
        Assert.Equal(("Saisie d'une opération", false), (saisie.Libelle, saisie.Sensible));
        // Un 403 est toujours sensible, même sur une route banale ; la recherche porte aussi sur le libellé.
        Assert.All(page.Entrees.Where(e => e.Resultat is "403" or "429"), e => Assert.True(e.Sensible));
        var parLibelle = await api.RechercherAuditAsync(new(PeriodeAudit.TrenteJours, FiltreAudit.Tous, "validation d'une", 1, 500), CancellationToken.None);
        Assert.All(parLibelle.Entrees, e => Assert.Equal("Validation d'une transaction", e.Libelle));
        Assert.NotEmpty(parLibelle.Entrees);
    }

    [Fact]
    public async Task Api_factice_sessions_fermeture_et_issues()
    {
        var api = new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var avant = await api.ListerSessionsAsync(CancellationToken.None);
        var courante = Assert.Single(avant, s => s.Courante);
        var autre = avant.First(s => !s.Courante);

        Assert.Equal(IssueFermetureSession.SessionCourante, await api.FermerSessionAsync(courante.Id, CancellationToken.None));
        Assert.Equal(IssueFermetureSession.Introuvable, await api.FermerSessionAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(IssueFermetureSession.Fermee, await api.FermerSessionAsync(autre.Id, CancellationToken.None));
        Assert.Equal(IssueFermetureSession.DejaFermee, await api.FermerSessionAsync(autre.Id, CancellationToken.None));

        var apres = await api.ListerSessionsAsync(CancellationToken.None);
        Assert.Equal(avant.Count - 1, apres.Count);
        Assert.DoesNotContain(apres, s => s.Id == autre.Id);
        Assert.Equal(apres.Count, (await api.LireStatistiquesAsync(CancellationToken.None)).SessionsOuvertes);
        Assert.True((await api.LireStatistiquesAsync(CancellationToken.None)).TransactionsExecutees > 0);
    }

    [Fact]
    public async Task Api_factice_parametres_avec_cles_uniques()
    {
        var api = new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var liste = await api.LireParametresAsync(CancellationToken.None);
        Assert.All(liste, p => Assert.Equal(OrigineParametre.ApiCore, p.Origine));
        Assert.Equal(liste.Count, liste.Select(p => p.Cle).Distinct().Count());
        Assert.Contains(liste, p => p.Cle == "Guichet:SeuilValidation");
        Assert.All(liste, p => Assert.Equal(p.Cle.StartsWith("Code:", StringComparison.Ordinal), p.Source == SourceParametre.Code));
    }

    // ---------- Sessions et tableau de bord ----------

    private static void NommerPostes(UsineBackOffice u)
    {
        u.Configuration["BackOffice:Postes:Noms:0:Adresse"] = "10.10.30.31";
        u.Configuration["BackOffice:Postes:Noms:0:Nom"] = "Guichet 1";
        u.Configuration["BackOffice:Postes:Noms:1:Adresse"] = "10.10.30.21";
        u.Configuration["BackOffice:Postes:Noms:1:Nom"] = "Conseil 2";
    }

    [Fact]
    public async Task Tableau_de_bord_sessions_avec_nom_du_poste_et_poste_inconnu_en_evidence()
    {
        await using var u = new UsineBackOffice();
        NommerPostes(u);
        var html = await PageAsync(u, "/Administration/TableauDeBord");

        Assert.Contains("Adresse IP", html);
        Assert.Contains("Guichet 1", html);
        Assert.Contains("Conseil 2", html);
        Assert.Contains("10.10.30.31", html);
        // Les postes sans nom configuré sont signalés dans une pastille, pas en texte brut.
        Assert.Matches(@"<span[^>]*>\s*poste inconnu\s*</span>", html);
        Assert.Contains("Votre session", html);
    }

    [Fact]
    public async Task Tableau_de_bord_fermer_la_session_bouton_desactive_pour_la_session_courante()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u, "/Administration/TableauDeBord");

        Assert.Contains($"fermer={FakeAdministrationApi.IdSession(1)}", html);
        Assert.DoesNotContain($"fermer={FakeAdministrationApi.IdSession(4)}", html);
        Assert.Matches(@"<button[^>]*disabled[^>]*>\s*Fermer la session", html);
    }

    [Fact]
    public async Task Fermeture_de_session_confirmation_puis_POST_avec_antiforgery()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur);
        var url = $"/Administration/TableauDeBord?fermer={FakeAdministrationApi.IdSession(1)}";
        var fenetre = WebUtility.HtmlDecode(await (await c.GetAsync(url)).Content.ReadAsStringAsync());
        Assert.Contains("fenetre-session", fenetre);
        Assert.Contains("guichet.01", fenetre);

        // Sans jeton antiforgery : refusé.
        var sans = await c.PostAsync("/Administration/TableauDeBord", new FormUrlEncodedContent([new("fermer", FakeAdministrationApi.IdSession(1).ToString())]));
        Assert.Equal(HttpStatusCode.BadRequest, sans.StatusCode);

        var jeton = await Formulaires.JetonAsync(c, url);
        var ok = await c.PostAsync("/Administration/TableauDeBord", Formulaires.Champs(jeton, ("fermer", FakeAdministrationApi.IdSession(1).ToString())));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);

        var apres = WebUtility.HtmlDecode(await (await c.GetAsync("/Administration/TableauDeBord")).Content.ReadAsStringAsync());
        Assert.Contains("Session fermée", apres);
        Assert.DoesNotContain($"fermer={FakeAdministrationApi.IdSession(1)}", apres);

        // Deuxième fermeture : la session n'existe plus, on le dit sans erreur.
        var encore = await c.PostAsync("/Administration/TableauDeBord", Formulaires.Champs(jeton, ("fermer", FakeAdministrationApi.IdSession(1).ToString())));
        Assert.Equal(HttpStatusCode.Redirect, encore.StatusCode);
        Assert.Contains("déjà fermée", WebUtility.HtmlDecode(await (await c.GetAsync("/Administration/TableauDeBord")).Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Fermeture_de_la_session_courante_refusee_avec_message()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur);
        var jeton = await Formulaires.JetonAsync(c, $"/Administration/TableauDeBord?fermer={FakeAdministrationApi.IdSession(1)}");

        var r = await c.PostAsync("/Administration/TableauDeBord", Formulaires.Champs(jeton, ("fermer", FakeAdministrationApi.IdSession(4).ToString())));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("propre session", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Fermeture_de_session_interdite_aux_autres_roles()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Comptable).PostAsync("/Administration/TableauDeBord",
            new FormUrlEncodedContent([new("fermer", FakeAdministrationApi.IdSession(1).ToString())]));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/AccesRefuse", r.Headers.Location!.OriginalString);
    }

    // ---------- Révocation de toutes les sessions d'un employé ----------

    private static Guid Guichetier => FakeAdministrationApi.IdEmploye("guichet.01");

    [Fact]
    public async Task Api_factice_revocation_ferme_toutes_les_sessions_de_l_employe()
    {
        var api = new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var avant = await api.ListerSessionsAsync(CancellationToken.None);

        Assert.Equal(IssueRevocationSessions.Faite, await api.RevoquerSessionsAsync(Guichetier, CancellationToken.None));
        Assert.Equal(IssueRevocationSessions.Introuvable, await api.RevoquerSessionsAsync(Guid.NewGuid(), CancellationToken.None));

        var apres = await api.ListerSessionsAsync(CancellationToken.None);
        Assert.DoesNotContain(apres, s => s.EmployeId == Guichetier);
        Assert.Equal(avant.Count(s => s.EmployeId != Guichetier), apres.Count);
        // Une seconde révocation ne trouve plus rien à fermer, sans erreur.
        Assert.Equal(IssueRevocationSessions.Faite, await api.RevoquerSessionsAsync(Guichetier, CancellationToken.None));
    }

    [Fact]
    public async Task Tableau_de_bord_bouton_revoquer_par_employe_desactive_sur_sa_propre_ligne()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u, "/Administration/TableauDeBord");

        Assert.Contains($"revoquer={Guichetier}", html);
        Assert.DoesNotContain($"revoquer={FakeAdministrationApi.IdEmploye("admin")}", html);
        Assert.Matches(@"<button[^>]*disabled[^>]*>\s*Révoquer toutes ses sessions", html);
    }

    [Fact]
    public async Task Revocation_confirmation_avec_le_nombre_de_sessions_puis_POST_avec_antiforgery()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur);
        var url = $"/Administration/TableauDeBord?revoquer={Guichetier}";
        var fenetre = WebUtility.HtmlDecode(await (await c.GetAsync(url)).Content.ReadAsStringAsync());
        Assert.Contains("fenetre-revocation", fenetre);
        Assert.Contains("guichet.01", fenetre);
        Assert.Contains("1 session ouverte sera fermée", fenetre);

        // Sans jeton antiforgery : refusé.
        var sans = await c.PostAsync("/Administration/TableauDeBord?handler=Revoquer", new FormUrlEncodedContent([new("revoquer", Guichetier.ToString())]));
        Assert.Equal(HttpStatusCode.BadRequest, sans.StatusCode);

        var jeton = await Formulaires.JetonAsync(c, url);
        var ok = await c.PostAsync("/Administration/TableauDeBord?handler=Revoquer", Formulaires.Champs(jeton, ("revoquer", Guichetier.ToString())));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);

        var apres = WebUtility.HtmlDecode(await (await c.GetAsync("/Administration/TableauDeBord")).Content.ReadAsStringAsync());
        Assert.Contains("Sessions révoquées", apres);
        Assert.DoesNotContain($"revoquer={Guichetier}", apres);
        Assert.DoesNotContain($"fermer={FakeAdministrationApi.IdSession(1)}", apres);

        // Employé inconnu : on le dit sans erreur.
        var inconnu = await c.PostAsync("/Administration/TableauDeBord?handler=Revoquer", Formulaires.Champs(jeton, ("revoquer", Guid.NewGuid().ToString())));
        Assert.Equal(HttpStatusCode.Redirect, inconnu.StatusCode);
        Assert.Contains("n'existe plus", WebUtility.HtmlDecode(await (await c.GetAsync("/Administration/TableauDeBord")).Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Revocation_de_ses_propres_sessions_refusee_avec_message()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Administrateur);
        var jeton = await Formulaires.JetonAsync(c, $"/Administration/TableauDeBord?revoquer={Guichetier}");

        var r = await c.PostAsync("/Administration/TableauDeBord?handler=Revoquer",
            Formulaires.Champs(jeton, ("revoquer", AuthentificationTest.EmployeId.ToString())));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("vos propres sessions", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Theory]
    [InlineData(RolesApi.RH)]
    [InlineData(RolesApi.Comptable)]
    public async Task Revocation_interdite_aux_autres_roles(string role)
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(role).PostAsync("/Administration/TableauDeBord?handler=Revoquer",
            new FormUrlEncodedContent([new("revoquer", Guichetier.ToString())]));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/AccesRefuse", r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Api_factice_parametres_reprennent_les_cles_de_l_API_Core()
    {
        // Clés de CatalogueParametres (API Core) : la fusion se fait sur la clé.
        var api = new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var cles = (await api.LireParametresAsync(CancellationToken.None)).Select(p => p.Cle).ToList();
        Assert.Contains("Guichet:FondsMaximum", cles);
        Assert.Contains("Code:SecondFacteur:EchecsMax", cles);
        Assert.Contains("Code:Connexion:Tentatives", cles);
        Assert.DoesNotContain(cles, c => c.StartsWith("Comptes:", StringComparison.Ordinal)); // l'API Core n'applique pas le dépôt initial
    }

    [Fact]
    public async Task Tableau_de_bord_compte_et_affiche_les_transactions_executees()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u, "/Administration/TableauDeBord");
        Assert.Contains("Transactions exécutées", html);
        Assert.Matches(@"Transactions exécutées[^<]*</dt><dd[^>]*>312<", html);
        Assert.Contains("Transactions validées", html);
    }

    [Fact]
    public async Task Tableau_de_bord_echecs_par_identifiant_et_par_adresse()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u, "/Administration/TableauDeBord");
        Assert.Contains("Échecs de connexion par identifiant", html);
        Assert.Contains("Échecs de connexion par adresse IP", html);
        Assert.Contains("10.10.30.22", html);
    }

    // ---------- Paramètres ----------

    private sealed class ApiParametres(params ParametreBanque[] parametres) : IAdministrationApi
    {
        public Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ParametreBanque>>(parametres);
        public Task<StatistiquesAdmin> LireStatistiquesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IssueFermetureSession> FermerSessionAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IssueRevocationSessions> RevoquerSessionsAsync(Guid employeId, CancellationToken ct) => throw new NotSupportedException();
        public Task<EchecsConnexion> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct) => throw new NotSupportedException();
        public Task<PageAudit> RechercherAuditAsync(RechercheAudit recherche, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<EntreeAudit>> ExporterAuditAsync(RechercheAudit recherche, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Parametres_fusionnes_une_regle_manquante_fournie_par_l_API_disparait()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u, "/Administration/Parametres");

        // Les règles du guichet sont déclarées par le module Guichet ; l'API Core les applique avec la même valeur : une seule ligne.
        Assert.DoesNotContain("(écran du guichet)", html);
        Assert.Equal(1, Regex.Count(html, "Montant minimum<"));
        // Le dépôt initial n'est pas appliqué par l'API Core : il reste signalé.
        Assert.Contains("Dépôt initial minimum", html);
        Assert.Contains("Non appliqué par l'API Core", html);
        Assert.Contains("Appliqué par le back-office", html);
        Assert.Contains("Appliqué par l'API Core", html);
        Assert.Contains("Modifiable dans la configuration", html);
        Assert.Contains("Fixé dans le code", html);
        Assert.DoesNotContain("Écart avec l'API Core", html);
    }

    [Fact]
    public async Task Parametres_fusionnes_avertissement_quand_le_back_office_double_l_API_avec_une_autre_valeur()
    {
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IAdministrationApi>(new ApiParametres(
            new ParametreBanque("Guichet", "Guichet:SeuilValidation", "Seuil de validation (quatre yeux)", "2000000", OrigineParametre.ApiCore, "Seuil de l'API.", SourceParametre.Configuration))));
        var html = await PageAsync(u, "/Administration/Parametres");

        Assert.Contains("Écart avec l'API Core", html);
        Assert.Contains(Format.Francs(2_000_000m), html);
        Assert.Contains(Format.Francs(1_000_000m), html);
        Assert.Contains("Seuil de validation (écran du guichet)", html); // déclaré par le module Guichet, pas recopié par l'Administration
        Assert.Contains("les deux valeurs doivent être alignées", html);
    }

    [Fact]
    public void Fusion_des_parametres_regles()
    {
        ParametreBanque Api(string cle, string valeur) => new("Guichet", cle, "L " + cle, valeur, OrigineParametre.ApiCore, "d", SourceParametre.Configuration);
        ParametreBanque Bo(string cle, string valeur, OrigineParametre o) => new("Guichet", cle, "L " + cle, valeur, o, "d", SourceParametre.Code);

        var groupes = VueParametres.Fusionner(
            [Api("A", "1000"), Api("B", "10"), Api("Guichet:MontantMax", "500000"), Api("Actif", "true")],
            [
                Bo("A", "1000.00", OrigineParametre.BackOffice),   // même valeur : une seule ligne
                Bo("B", "11", OrigineParametre.BackOffice),        // valeur différente : avertissement
                Bo("C", "5", OrigineParametre.Manquant),           // inconnue de l'API : reste « manquante »
                Bo("Guichet:MontantMax", "1", OrigineParametre.Manquant), // fournie par l'API : disparaît
            ]);

        var lignes = groupes.SelectMany(g => g.Lignes).ToList();
        Assert.Equal(["A", "B", "Guichet:MontantMax", "Actif", "B", "C"], lignes.Select(l => l.Cle));
        Assert.Null(lignes[0].Avertissement);
        Assert.Equal(OrigineParametre.BackOffice, lignes[4].Origine);
        Assert.Contains("10", lignes[4].Avertissement!);
        Assert.Equal(OrigineParametre.Manquant, lignes[5].Origine);
        Assert.Equal(Format.Francs(500_000m), lignes[2].Valeur);
        Assert.Equal("Oui", lignes[3].Valeur);
        Assert.Equal(Format.Entier(1000), lignes[0].Valeur);
        Assert.Equal(SourceParametre.Configuration, lignes[0].Source);
        Assert.Equal(SourceParametre.Code, lignes[4].Source);
    }

    [Fact]
    public async Task Configuration_des_postes_lue_une_seule_fois_malgre_deux_modules()
    {
        // Administration et RH lisent tous deux BackOffice:Postes : une double liaison doublerait les listes.
        await using var u = new UsineBackOffice();
        NommerPostes(u);
        var postes = u.Services.GetRequiredService<IOptions<ConfigurationPostes>>().Value;
        Assert.Equal(2, postes.Noms.Count);
        Assert.Single(postes.ReseauxInternes);
        var html = await PageAsync(u, "/Administration/Postes");
        Assert.Equal(1, Regex.Count(html, "Guichet 1"));
    }

    [Fact]
    public void Configuration_des_postes()
    {
        var c = new ConfigurationPostes { ReseauxInternes = ["10.10.30.0/24"], Noms = [new() { Adresse = "10.10.30.12", Nom = "Poste 12" }] };
        Assert.True(c.EstInterne("10.10.30.7"));
        Assert.False(c.EstInterne("192.168.1.1"));
        Assert.False(c.EstInterne("pas-une-ip"));
        Assert.Equal("Poste 12", c.NomDe("10.10.30.12"));
        Assert.Equal("Poste 12", c.NomAffiche("10.10.30.12"));
        Assert.Equal("poste inconnu", c.NomAffiche("10.10.30.99"));
        Assert.Equal("Poste 12", c.NomDe("::ffff:10.10.30.12")); // même poste vu en IPv6 (pile double)
    }

    [Fact]
    public void Il_y_a()
    {
        var m = DateTimeOffset.UtcNow;
        Assert.Equal("à l'instant", VueTableauDeBordAdmin.IlYA(m.AddSeconds(-10), m));
        Assert.Equal("il y a 3 min", VueTableauDeBordAdmin.IlYA(m.AddMinutes(-3), m));
        Assert.Equal("il y a 2 h 05", VueTableauDeBordAdmin.IlYA(m.AddMinutes(-125), m));
    }
}
