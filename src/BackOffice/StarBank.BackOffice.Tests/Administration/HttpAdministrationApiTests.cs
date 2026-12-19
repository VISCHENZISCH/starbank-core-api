using System.Net;
using System.Text;
using System.Web;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Modules;

namespace StarBank.BackOffice.Tests.Administration;

/// <summary>HttpAdministrationApi face à un faux serveur qui renvoie du XML tel que l'API Core l'émet.</summary>
public class HttpAdministrationApiTests
{
    private static readonly Guid IdSession = Guid.Parse("5e550000-0000-4000-8000-000000000001");

    /// <summary>Samedi 19 décembre 2026, 23 h 30 UTC : déjà dimanche 20 décembre, 0 h 30, à l'agence (UTC+1).</summary>
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 19, 23, 30, 0, TimeSpan.Zero);

    private sealed class HorlogeFixe(DateTimeOffset maintenant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => maintenant;
    }

    private sealed record Appel(HttpMethod Methode, string Chemin, string Corps)
    {
        public string Route => Chemin.Split('?')[0];
        public System.Collections.Specialized.NameValueCollection Requete =>
            HttpUtility.ParseQueryString(Chemin.Contains('?') ? Chemin[(Chemin.IndexOf('?') + 1)..] : "");
    }

    private sealed class FauxServeur(Func<Appel, (HttpStatusCode, string)> reponse) : HttpMessageHandler
    {
        public List<Appel> Appels { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var corps = requete.Content is null ? "" : await requete.Content.ReadAsStringAsync(ct);
            var appel = new Appel(requete.Method, requete.RequestUri!.PathAndQuery, corps);
            Appels.Add(appel);
            var (statut, xml) = reponse(appel);
            return new HttpResponseMessage(statut) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };
        }
    }

    private static (HttpAdministrationApi Api, FauxServeur Serveur) Creer(Func<Appel, (HttpStatusCode, string)> reponse)
    {
        var serveur = new FauxServeur(reponse);
        return (new HttpAdministrationApi(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }, new HorlogeFixe(Maintenant)), serveur);
    }

    private static string Probleme(int statut, string code, string detail) =>
        $"""<problem xmlns="urn:ietf:rfc:7807"><title>Refus</title><status>{statut}</status><detail>{detail}</detail><code>{code}</code></problem>""";

    private static CancellationToken Ct => CancellationToken.None;

    // ---------- Statistiques ----------

    [Fact]
    public async Task Statistiques_lisent_executees_et_sessions_ouvertes()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK,
            """
            <Statistiques><GenereLe>2026-12-19T23:30:00Z</GenereLe>
              <Employes><Total>18</Total><Actifs>16</Actifs><MotDePasseProvisoire>2</MotDePasseProvisoire>
                <ParRole><Role Nom="Guichetier" Total="4" Actifs="4" /><Role Nom="Administrateur" Total="3" Actifs="2" /></ParRole></Employes>
              <Clients><Total>412</Total><Actifs>398</Actifs></Clients>
              <Comptes><Total>587</Total><Bloques>9</Bloques><ParDevise><Devise Code="XOF" Comptes="579" Encours="4128500000.50" /></ParDevise></Comptes>
              <Transactions><EnAttente>4</EnAttente><Validees>1284</Validees><Rejetees>97</Rejetees><Executees>312</Executees><SaisiesAujourdhui>9</SaisiesAujourdhui></Transactions>
              <Securite24h><Depuis>2026-12-18T23:30:00Z</Depuis><ConnexionsReussies>40</ConnexionsReussies><ConnexionsEchouees>3</ConnexionsEchouees>
                <JetonsRefuses>1</JetonsRefuses><AccesInterdits>2</AccesInterdits><LimitesAtteintes>1</LimitesAtteintes><ErreursServeur>0</ErreursServeur></Securite24h>
              <SessionsOuvertes>7</SessionsOuvertes>
            </Statistiques>
            """));

        var s = await api.LireStatistiquesAsync(Ct);

        Assert.Equal(("GET", "/api/admin/statistiques"), (serveur.Appels.Single().Methode.Method, serveur.Appels.Single().Route));
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 23, 30, 0, TimeSpan.Zero), s.GenereLe);
        Assert.Equal((18, 16, 2), (s.EmployesTotal, s.EmployesActifs, s.MotsDePasseProvisoires));
        Assert.Equal(("Administrateur", 3, 2), (s.ParRole[1].Role, s.ParRole[1].Total, s.ParRole[1].Actifs));
        Assert.Equal((4, 1284, 97, 312, 9), (s.TransactionsEnAttente, s.TransactionsValidees, s.TransactionsRejetees, s.TransactionsExecutees, s.TransactionsSaisiesAujourdhui));
        Assert.Equal(7, s.SessionsOuvertes);
        Assert.Equal(4_128_500_000.50m, s.ParDevise.Single().Encours);
        Assert.Equal((40, 3, 1, 2, 1, 0), (s.Securite.ConnexionsReussies, s.Securite.ConnexionsEchouees, s.Securite.JetonsRefuses,
            s.Securite.AccesInterdits, s.Securite.LimitesAtteintes, s.Securite.ErreursServeur));
    }

    // ---------- Sessions ----------

    private const string Sessions =
        """
        <Sessions>
          <Session><Id>5e550000-0000-4000-8000-000000000002</Id><EmployeId>6f1c2a4e-0000-4000-8000-000000000002</EmployeId><Login>conseiller.02</Login>
            <Role>Conseiller</Role><AdresseIp>10.10.30.21</AdresseIp><OuverteLe>2026-12-19T19:00:00Z</OuverteLe>
            <DerniereActivite>2026-12-19T23:00:00Z</DerniereActivite><ExpireLe>2026-12-20T03:00:00Z</ExpireLe><Courante>false</Courante></Session>
          <Session><Id>5e550000-0000-4000-8000-000000000001</Id><EmployeId>6f1c2a4e-0000-4000-8000-000000000001</EmployeId><Login>admin</Login>
            <Role>Administrateur</Role><AdresseIp>127.0.0.1</AdresseIp><OuverteLe>2026-12-19T22:50:00Z</OuverteLe>
            <DerniereActivite>2026-12-19T23:29:00Z</DerniereActivite><ExpireLe>2026-12-20T06:50:00Z</ExpireLe><Courante>true</Courante></Session>
        </Sessions>
        """;

    [Fact]
    public async Task Lister_les_sessions_les_plus_recemment_actives_d_abord()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Sessions));

        var liste = await api.ListerSessionsAsync(Ct);

        Assert.Equal("/api/admin/sessions", serveur.Appels.Single().Route);
        Assert.Equal(["admin", "conseiller.02"], liste.Select(s => s.Login));
        var admin = liste[0];
        Assert.Equal((IdSession, "Administrateur", "127.0.0.1", true), (admin.Id, admin.Role, admin.AdresseIp, admin.Courante));
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 22, 50, 0, TimeSpan.Zero), admin.OuverteLe);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 6, 50, 0, TimeSpan.Zero), admin.ExpireLe);
        Assert.False(liste[1].Courante);
        Assert.Equal(Guid.Parse("6f1c2a4e-0000-4000-8000-000000000002"), liste[1].EmployeId);
    }

    [Fact]
    public async Task Une_liste_de_sessions_vide_est_lisible()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.OK, "<Sessions />"));
        Assert.Empty(await api.ListerSessionsAsync(Ct));
    }

    [Fact]
    public async Task Fermer_une_session_poste_sur_la_route_et_rend_Fermee_sur_204()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.NoContent, ""));

        var issue = await api.FermerSessionAsync(IdSession, Ct);

        Assert.Equal(IssueFermetureSession.Fermee, issue);
        Assert.Equal((HttpMethod.Post, $"/api/admin/sessions/{IdSession}/fermer"), (serveur.Appels.Single().Methode, serveur.Appels.Single().Route));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "", IssueFermetureSession.Introuvable)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "SessionFermee", IssueFermetureSession.DejaFermee)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "SessionCourante", IssueFermetureSession.SessionCourante)]
    public async Task Fermer_une_session_les_refus_connus_deviennent_des_issues(HttpStatusCode statut, string code, IssueFermetureSession attendue)
    {
        var (api, _) = Creer(_ => (statut, Probleme((int)statut, code, "Refus de l'API.")));
        Assert.Equal(attendue, await api.FermerSessionAsync(IdSession, Ct));
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, "CodeInconnu")]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    public async Task Fermer_une_session_les_autres_erreurs_restent_des_exceptions(HttpStatusCode statut, string code)
    {
        var (api, _) = Creer(_ => (statut, Probleme((int)statut, code, "Refus de l'API.")));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => api.FermerSessionAsync(IdSession, Ct));
        Assert.Equal(statut, e.Statut);
    }

    // ---------- Révocation des sessions d'un employé ----------

    private static readonly Guid IdEmploye = Guid.Parse("6f1c2a4e-0000-4000-8000-000000000201");

    [Fact]
    public async Task Revoquer_poste_sur_la_route_de_l_employe_et_rend_Faite_sur_200()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, $"<Employe><Id>{IdEmploye}</Id><Login>guichet.01</Login></Employe>"));

        var issue = await api.RevoquerSessionsAsync(IdEmploye, Ct);

        Assert.Equal(IssueRevocationSessions.Faite, issue);
        Assert.Equal((HttpMethod.Post, $"/api/admin/employes/{IdEmploye}/revoquer-sessions"), (serveur.Appels.Single().Methode, serveur.Appels.Single().Route));
    }

    [Fact]
    public async Task Revoquer_un_employe_inconnu_rend_Introuvable()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.NotFound, Probleme(404, "", "Employé introuvable.")));
        Assert.Equal(IssueRevocationSessions.Introuvable, await api.RevoquerSessionsAsync(IdEmploye, Ct));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Revoquer_les_autres_erreurs_restent_des_exceptions(HttpStatusCode statut)
    {
        var (api, _) = Creer(_ => (statut, Probleme((int)statut, "", "Refus de l'API.")));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => api.RevoquerSessionsAsync(IdEmploye, Ct));
        Assert.Equal(statut, e.Statut);
    }

    // ---------- Échecs de connexion ----------

    [Fact]
    public async Task Echecs_de_connexion_par_identifiant_et_par_adresse()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK,
            """
            <EchecsConnexion><Depuis>2026-12-18T23:30:00Z</Depuis><TotalEchecs>5</TotalEchecs><TotalBloquees>2</TotalBloquees>
              <ParLogin>
                <EchecLogin><Login>conseiller.05</Login><LoginExistant>true</LoginExistant><Echecs>3</Echecs><DerniereTentative>2026-12-19T23:16:00Z</DerniereTentative></EchecLogin>
                <EchecLogin><Login>jean</Login><LoginExistant>false</LoginExistant><Echecs>2</Echecs><DerniereTentative>2026-12-19T21:00:00Z</DerniereTentative></EchecLogin>
              </ParLogin>
              <ParAdresseIp>
                <EchecAdresseIp><AdresseIp>10.10.30.22</AdresseIp><Echecs>5</Echecs><Bloquees>2</Bloquees><LoginsDistincts>2</LoginsDistincts><DerniereTentative>2026-12-19T23:16:00Z</DerniereTentative></EchecAdresseIp>
              </ParAdresseIp>
            </EchecsConnexion>
            """));

        var depuis = new DateTimeOffset(2026, 12, 18, 23, 30, 0, TimeSpan.Zero);
        var e = await api.ListerEchecsConnexionAsync(depuis, Ct);

        var appel = serveur.Appels.Single();
        Assert.Equal("/api/admin/securite/echecs-connexion", appel.Route);
        Assert.Equal(depuis, DateTimeOffset.Parse(appel.Requete["depuis"]!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal((5, 2), (e.TotalEchecs, e.TotalBloquees));
        Assert.Equal(("conseiller.05", true, 3), (e.ParLogin[0].Login, e.ParLogin[0].LoginExistant, e.ParLogin[0].Echecs));
        Assert.False(e.ParLogin[1].LoginExistant);
        Assert.Equal(("10.10.30.22", 5, 2, 2), (e.ParAdresse[0].AdresseIp, e.ParAdresse[0].Echecs, e.ParAdresse[0].Bloquees, e.ParAdresse[0].LoginsDistincts));
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 23, 16, 0, TimeSpan.Zero), e.ParAdresse[0].Dernier);
    }

    // ---------- Journal d'audit ----------

    private static string Entree(int n, string? libelle = "Validation d'une transaction", bool sensible = true, string login = "compta.01")
    {
        var champLibelle = libelle is null ? "" : "<Libelle>" + libelle + "</Libelle>";
        var champLogin = login.Length == 0 ? "" : "<Login>" + login + "</Login>";
        return $$"""
            <EntreeAudit><Id>ad0a0d17-0000-4000-8000-{{n:D12}}</Id><Horodatage>2026-12-19T22:{{n % 60:D2}}:00Z</Horodatage><EmployeId>6f1c2a4e-0000-4000-8000-000000000003</EmployeId>
              {{champLogin}}<Action>POST api/transactions/{id:guid}/valider</Action><Ressource>/api/transactions/x/valider</Ressource>
              <AdresseIp>10.10.30.41</AdresseIp><Resultat>200</Resultat>{{champLibelle}}<Sensible>{{sensible.ToString().ToLowerInvariant()}}</Sensible></EntreeAudit>
            """;
    }

    private static string Journal(int total, int page, int taille, IEnumerable<string> entrees) =>
        $"""
        <JournalAudit><Total>{total}</Total><Page>{page}</Page><Taille>{taille}</Taille>{string.Concat(entrees)}
          <Resume><Evenements>1203</Evenements><Sensibles>88</Sensibles><Refuses>12</Refuses><Employes>9</Employes></Resume></JournalAudit>
        """;

    [Fact]
    public async Task Rechercher_transmet_periode_texte_filtre_et_page_et_lit_libelle_sensible_resume()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Journal(1, 1, 20, [Entree(1), Entree(2, libelle: null, sensible: false, login: "")])));

        var page = await api.RechercherAuditAsync(new RechercheAudit(PeriodeAudit.SeptJours, FiltreAudit.Sensibles, "  Valider & co ", 1, 20), Ct);

        var appel = serveur.Appels.Single();
        Assert.Equal("/api/audit", appel.Route);
        // 7 jours = aujourd'hui compris, à minuit heure de l'agence (dimanche 20 décembre, 0 h 30 là-bas) ; jusqua = maintenant.
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.FromHours(1)), DateTimeOffset.Parse(appel.Requete["depuis"]!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(Maintenant, DateTimeOffset.Parse(appel.Requete["jusqua"]!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("Valider & co", appel.Requete["q"]);
        Assert.Equal("true", appel.Requete["sensible"]);
        Assert.Null(appel.Requete["famille"]);
        Assert.Equal(("1", "20"), (appel.Requete["page"], appel.Requete["taille"]));

        Assert.Equal((1, 1, 20), (page.Total, page.Page, page.Taille));
        Assert.Equal(new ResumeAudit(1203, 88, 12, 9), page.Resume);
        var e = page.Entrees[0];
        Assert.Equal(("Validation d'une transaction", true, "compta.01"), (e.Libelle, e.Sensible, e.Login));
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 22, 1, 0, TimeSpan.Zero), e.Horodatage);
        // Sans libellé, l'action tient lieu de libellé ; sans login, l'appel n'était pas authentifié.
        Assert.Equal(("POST api/transactions/{id:guid}/valider", false), (page.Entrees[1].Libelle, page.Entrees[1].Sensible));
        Assert.Null(page.Entrees[1].Login);
    }

    [Fact]
    public async Task Rechercher_famille_refus_et_aujourd_hui()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Journal(0, 1, 20, [])));

        await api.RechercherAuditAsync(new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Refuses, null, 1, 20), Ct);

        var appel = serveur.Appels.Single();
        Assert.Equal("refus", appel.Requete["famille"]);
        Assert.Null(appel.Requete["sensible"]);
        Assert.Null(appel.Requete["q"]);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.FromHours(1)), DateTimeOffset.Parse(appel.Requete["depuis"]!, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Rechercher_limite_la_taille_de_page_a_500()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Journal(0, 1, 500, [])));
        await api.RechercherAuditAsync(new RechercheAudit(PeriodeAudit.TrenteJours, FiltreAudit.Tous, null, 1, 9_999), Ct);
        Assert.Equal("500", serveur.Appels.Single().Requete["taille"]);
    }

    [Fact]
    public async Task Rechercher_au_dela_de_la_derniere_page_rend_la_derniere()
    {
        var (api, serveur) = Creer(a => a.Requete["page"] == "9"
            ? (HttpStatusCode.OK, Journal(45, 9, 20, []))
            : (HttpStatusCode.OK, Journal(45, 3, 20, [Entree(1)])));

        var page = await api.RechercherAuditAsync(new RechercheAudit(PeriodeAudit.SeptJours, FiltreAudit.Tous, null, 9, 20), Ct);

        Assert.Equal(["9", "3"], serveur.Appels.Select(a => a.Requete["page"]));
        Assert.Equal(3, page.Page);
        Assert.Single(page.Entrees);
    }

    [Fact]
    public async Task Exporter_parcourt_les_pages_de_500_jusqu_au_total()
    {
        var (api, serveur) = Creer(a =>
        {
            var p = int.Parse(a.Requete["page"]!);
            var n = Math.Min(500, 1_203 - (p - 1) * 500);
            return (HttpStatusCode.OK, Journal(1_203, p, 500, Enumerable.Range(1, n).Select(i => Entree((p - 1) * 500 + i))));
        });

        var liste = await api.ExporterAuditAsync(new RechercheAudit(PeriodeAudit.TrenteJours, FiltreAudit.Sensibles, "valid", 1, IAdministrationApi.ExportMaximum), Ct);

        Assert.Equal(1_203, liste.Count);
        Assert.Equal(["1", "2", "3"], serveur.Appels.Select(a => a.Requete["page"]));
        Assert.All(serveur.Appels, a =>
        {
            Assert.Equal("500", a.Requete["taille"]);
            Assert.Equal("valid", a.Requete["q"]);
            Assert.Equal("true", a.Requete["sensible"]);
        });
    }

    [Fact]
    public async Task Exporter_s_arrete_a_ExportMaximum()
    {
        var (api, serveur) = Creer(a =>
        {
            var p = int.Parse(a.Requete["page"]!);
            return (HttpStatusCode.OK, Journal(20_000, p, 500, Enumerable.Range(1, 500).Select(i => Entree((p - 1) * 500 + i))));
        });

        var liste = await api.ExporterAuditAsync(new RechercheAudit(PeriodeAudit.TrenteJours, FiltreAudit.Tous, null, 1, IAdministrationApi.ExportMaximum), Ct);

        Assert.Equal(IAdministrationApi.ExportMaximum, liste.Count);
        Assert.Equal(10, serveur.Appels.Count);
    }

    [Fact]
    public async Task Exporter_un_journal_vide()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Journal(0, 1, 500, [])));
        Assert.Empty(await api.ExporterAuditAsync(new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Tous, null, 1, 5_000), Ct));
        Assert.Single(serveur.Appels);
    }

    // ---------- Paramètres ----------

    [Fact]
    public async Task Parametres_gardent_la_cle_la_valeur_invariante_et_l_origine_API()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK,
            """
            <Parametres>
              <Parametre><Categorie>Guichet</Categorie><Cle>Guichet:SeuilValidation</Cle><Libelle>Seuil de validation</Libelle><Valeur>1000000</Valeur><Description>Au-delà, validation.</Description><Source>Configuration</Source></Parametre>
              <Parametre><Categorie>Sécurité</Categorie><Cle>SecondFacteur:Actif</Cle><Libelle>Second facteur</Libelle><Valeur>true</Valeur><Description>Code à 6 chiffres.</Description><Source>Code</Source></Parametre>
            </Parametres>
            """));

        var liste = await api.LireParametresAsync(Ct);

        Assert.Equal("/api/admin/parametres", serveur.Appels.Single().Route);
        Assert.Equal(2, liste.Count);
        Assert.Equal(new ParametreBanque("Guichet", "Guichet:SeuilValidation", "Seuil de validation", "1000000", OrigineParametre.ApiCore, "Au-delà, validation.", SourceParametre.Configuration), liste[0]);
        Assert.Equal(("Sécurité", "true"), (liste[1].Categorie, liste[1].Valeur));
    }

    // ---------- Erreurs ----------

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Une_erreur_de_l_API_reste_une_ApiCoreException(HttpStatusCode statut)
    {
        var (api, _) = Creer(_ => (statut, ""));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => api.ListerSessionsAsync(Ct));
        Assert.Equal(statut, e.Statut);
        await Assert.ThrowsAsync<ApiCoreException>(() => api.LireStatistiquesAsync(Ct));
        await Assert.ThrowsAsync<ApiCoreException>(() => api.LireParametresAsync(Ct));
        await Assert.ThrowsAsync<ApiCoreException>(() => api.RechercherAuditAsync(new RechercheAudit(PeriodeAudit.SeptJours, FiltreAudit.Tous, null, 1, 20), Ct));
    }
}
