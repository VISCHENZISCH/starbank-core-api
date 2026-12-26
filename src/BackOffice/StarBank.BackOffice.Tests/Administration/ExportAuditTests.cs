using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Administration;

/// <summary>Client HTTP : l'export de l'API Core est livré octet pour octet, la vérification envoie le fichier tel quel.</summary>
public class HttpExportAuditTests
{
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private sealed class HorlogeFixe : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Maintenant;
    }

    private sealed class Serveur(Func<HttpRequestMessage, HttpResponseMessage> reponse) : HttpMessageHandler
    {
        public HttpRequestMessage? Requete { get; private set; }
        public byte[]? CorpsRecu { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            Requete = requete;
            CorpsRecu = requete.Content is null ? null : await requete.Content.ReadAsByteArrayAsync(ct);
            return reponse(requete);
        }
    }

    private static HttpAdministrationApi Api(Serveur serveur) =>
        new(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }, new HorlogeFixe());

    private static HttpResponseMessage Fichier(byte[] octets, string? nom)
    {
        var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(octets) };
        r.Content.Headers.ContentType = new MediaTypeHeaderValue("application/xml") { CharSet = "utf-8" };
        if (nom is not null) r.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = $"\"{nom}\"" };
        return r;
    }

    [Fact]
    public async Task L_export_rend_les_octets_de_l_api_sans_les_toucher_et_transmet_les_filtres()
    {
        // Indentation, fins de ligne CRLF et espaces finaux : une réécriture casserait l'empreinte.
        var original = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ExportAudit Depuis=\"a\" Jusqua=\"b\">\r\n  <Empreinte Algorithme=\"SHA-256\">abc</Empreinte>  \r\n</ExportAudit>");
        var serveur = new Serveur(_ => Fichier(original, "audit-20261213-0000_20261219-1200.xml"));

        var export = await Api(serveur).ExporterAuditAsync(new RechercheAudit(PeriodeAudit.SeptJours, FiltreAudit.Sensibles, "valid é", 1, 20), default);

        Assert.Equal(original, export.Contenu);
        Assert.Equal("audit-20261213-0000_20261219-1200.xml", export.NomFichier);
        Assert.Equal("/api/admin/audit/export", serveur.Requete!.RequestUri!.AbsolutePath);
        var requete = System.Web.HttpUtility.ParseQueryString(serveur.Requete.RequestUri.Query);
        Assert.Equal("2026-12-13T00:00:00.0000000+01:00", requete["depuis"]);
        Assert.Equal("2026-12-19T12:00:00.0000000+00:00", requete["jusqua"]);
        Assert.Equal("valid é", requete["q"]);
        Assert.Equal("true", requete["sensible"]);
        Assert.Null(requete["famille"]);
    }

    [Fact]
    public async Task Le_filtre_refus_demande_la_famille_refus()
    {
        var serveur = new Serveur(_ => Fichier([1], "audit.xml"));
        await Api(serveur).ExporterAuditAsync(new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Refuses, null, 1, 20), default);
        var requete = System.Web.HttpUtility.ParseQueryString(serveur.Requete!.RequestUri!.Query);
        Assert.Equal("refus", requete["famille"]);
        Assert.Null(requete["q"]);
        Assert.Null(requete["sensible"]);
    }

    [Theory]
    [InlineData("a b.xml")]
    [InlineData("export.exe")]
    [InlineData(null)]
    public async Task Un_nom_de_fichier_douteux_est_remplace_par_un_nom_date(string? nom)
    {
        var export = await Api(new Serveur(_ => Fichier([1], nom))).ExporterAuditAsync(new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Tous, null, 1, 20), default);
        Assert.Equal("journal-audit-20261219-1200.xml", export.NomFichier);
    }

    [Fact]
    public async Task Un_chemin_dans_le_nom_de_fichier_est_retire()
    {
        var export = await Api(new Serveur(_ => Fichier([1], "..\\..\\evil.xml"))).ExporterAuditAsync(new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Tous, null, 1, 20), default);
        Assert.Equal("evil.xml", export.NomFichier);
    }

    [Fact]
    public async Task Un_export_trop_volumineux_est_refuse()
    {
        var serveur = new Serveur(_ =>
        {
            var r = Fichier([1], "audit.xml");
            r.Content.Headers.ContentLength = IAdministrationApi.TailleMaxExport + 1;
            return r;
        });
        var e = await Assert.ThrowsAsync<ApiCoreException>(() =>
            Api(serveur).ExporterAuditAsync(new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Tous, null, 1, 20), default));
        Assert.Contains("taille admise", e.Message);
    }

    [Fact]
    public async Task Un_export_refuse_par_l_api_reste_une_erreur_api()
    {
        var serveur = new Serveur(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() =>
            Api(serveur).ExporterAuditAsync(new RechercheAudit(PeriodeAudit.Aujourdhui, FiltreAudit.Tous, null, 1, 20), default));
        Assert.Equal(HttpStatusCode.Forbidden, e.Statut);
    }

    private static HttpResponseMessage Xml(HttpStatusCode statut, string corps) =>
        new(statut) { Content = new StringContent(corps, Encoding.UTF8, "application/xml") };

    [Fact]
    public async Task La_verification_envoie_le_fichier_tel_quel_et_lit_le_verdict_avec_date_et_auteur()
    {
        var fichier = Encoding.UTF8.GetBytes("<ExportAudit>\r\n  <x/>  </ExportAudit>");
        var serveur = new Serveur(_ => Xml(HttpStatusCode.OK,
            "<VerificationExport><Authentique>true</Authentique><Verdict>Authentique : ok.</Verdict><ContenuIntact>true</ContenuIntact>" +
            "<EnregistreAuJournal>true</EnregistreAuJournal><EmpreinteFichier>abc</EmpreinteFichier><EmpreinteRecalculee>abc</EmpreinteRecalculee>" +
            "<NombreEntrees>42</NombreEntrees><ExporteLe>2026-12-10T08:00:00Z</ExporteLe><ExportePar>admin.01</ExportePar></VerificationExport>"));

        var v = await Api(serveur).VerifierExportAsync(fichier, default);

        Assert.Equal(fichier, serveur.CorpsRecu);
        Assert.Equal(HttpMethod.Post, serveur.Requete!.Method);
        Assert.Equal("/api/admin/audit/export/verifier", serveur.Requete.RequestUri!.AbsolutePath);
        Assert.Equal("application/xml", serveur.Requete.Content!.Headers.ContentType!.MediaType);
        Assert.Equal(IssueVerificationExport.Integre, v.Issue);
        Assert.Equal(42, v.NombreEntrees);
        Assert.Equal("admin.01", v.ExportePar);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero), v.ExporteLe);
    }

    [Theory]
    [InlineData(true, true, true, IssueVerificationExport.Integre)]
    [InlineData(false, true, false, IssueVerificationExport.Inconnu)]
    [InlineData(false, false, false, IssueVerificationExport.Modifie)]
    [InlineData(false, false, true, IssueVerificationExport.Modifie)]
    public void L_issue_distingue_integre_modifie_et_inconnu(bool authentique, bool intact, bool enregistre, IssueVerificationExport attendu) =>
        Assert.Equal(attendu, new VerificationExport(authentique, intact, enregistre, "v", 1, "a", "b", null, null).Issue);

    [Fact]
    public async Task Un_fichier_refuse_en_422_remonte_le_detail()
    {
        var serveur = new Serveur(_ => Xml(HttpStatusCode.UnprocessableEntity,
            "<problem xmlns=\"urn:ietf:rfc:7807\"><title>Règle métier non respectée</title><status>422</status><detail>Ce fichier n'est pas un export du journal d'audit.</detail></problem>"));
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => Api(serveur).VerifierExportAsync([1, 2], default));
        Assert.True(e.EstRefusMetier);
        Assert.Contains("n'est pas un export", e.Probleme!.Detail);
    }
}

/// <summary>Export et vérification de démonstration : même format et même empreinte que l'API Core.</summary>
public class FakeExportAuditTests
{
    private static FakeAdministrationApi Api() => new(Options.Create(new DemoOptions()), TimeProvider.System);
    private static readonly RechercheAudit Recherche = new(PeriodeAudit.TrenteJours, FiltreAudit.Sensibles, null, 1, 20);

    [Fact]
    public async Task Un_export_factice_se_verifie_comme_integre()
    {
        var api = Api();
        var export = await api.ExporterAuditAsync(Recherche, default);

        var v = await api.VerifierExportAsync(export.Contenu, default);

        Assert.EndsWith(".xml", export.NomFichier);
        Assert.Equal(IssueVerificationExport.Integre, v.Issue);
        Assert.True(v.NombreEntrees > 0);
        Assert.Equal("admin", v.ExportePar);
        Assert.NotNull(v.ExporteLe);
    }

    [Fact]
    public async Task Un_export_filtre_declare_ses_filtres_et_ne_peut_pas_les_perdre()
    {
        var api = Api();
        var export = await api.ExporterAuditAsync(Recherche, default);

        var v = await api.VerifierExportAsync(export.Contenu, default);
        Assert.Equal("sensible=true", v.Filtres);
        Assert.Equal("Export filtré : sensible=true", VueVerificationExport.Depuis(v).Contenu);

        var sansFiltre = Encoding.UTF8.GetString(export.Contenu).Replace(" Filtres=\"sensible=true\"", "");
        Assert.Equal(IssueVerificationExport.Modifie, (await api.VerifierExportAsync(Encoding.UTF8.GetBytes(sansFiltre), default)).Issue);
    }

    [Fact]
    public async Task Un_export_factice_modifie_est_detecte()
    {
        var api = Api();
        var export = await api.ExporterAuditAsync(Recherche, default);
        var texte = Encoding.UTF8.GetString(export.Contenu).Replace("<Sensible>true</Sensible>", "<Sensible>false</Sensible>");

        var v = await api.VerifierExportAsync(Encoding.UTF8.GetBytes(texte), default);

        Assert.Equal(IssueVerificationExport.Modifie, v.Issue);
    }

    [Theory]
    [InlineData(" GenerePar=\"admin\"", " GenerePar=\"pirate\"")]
    [InlineData(" Version=\"2\"", "")]
    public async Task L_auteur_d_un_export_factice_ne_peut_pas_etre_change(string avant, string apres)
    {
        var api = Api();
        var texte = Encoding.UTF8.GetString((await api.ExporterAuditAsync(Recherche, default)).Contenu);
        Assert.Contains(avant, texte);

        var v = await api.VerifierExportAsync(Encoding.UTF8.GetBytes(texte.Replace(avant, apres)), default);

        Assert.Equal(IssueVerificationExport.Modifie, v.Issue);
    }

    [Fact]
    public async Task Un_export_d_une_autre_instance_est_inconnu()
    {
        var export = await Api().ExporterAuditAsync(Recherche, default);
        var v = await Api().VerifierExportAsync(export.Contenu, default);
        Assert.Equal(IssueVerificationExport.Inconnu, v.Issue);
        Assert.Null(v.ExporteLe);
    }

    [Fact]
    public async Task Un_fichier_qui_n_est_pas_un_export_est_refuse_en_422()
    {
        var e = await Assert.ThrowsAsync<ApiCoreException>(() => Api().VerifierExportAsync(Encoding.UTF8.GetBytes("<Autre/>"), default));
        Assert.True(e.EstRefusMetier);
        e = await Assert.ThrowsAsync<ApiCoreException>(() => Api().VerifierExportAsync(Encoding.UTF8.GetBytes("pas du xml"), default));
        Assert.Contains("illisible", e.Probleme!.Detail);
    }
}

public class PagesExportAuditTests
{
    private static async Task<string> PageAsync(HttpClient client, string url)
    {
        var r = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return System.Net.WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    private static async Task<string> VerifierAsync(HttpClient client, byte[] contenu, string nom = "export.xml")
    {
        var jeton = await Formulaires.JetonAsync(client, "/Administration/VerifierExport");
        var corps = new MultipartFormDataContent { { new StringContent(jeton), "__RequestVerificationToken" } };
        var fichier = new ByteArrayContent(contenu);
        fichier.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
        corps.Add(fichier, "fichier", nom);
        var r = await client.PostAsync("/Administration/VerifierExport", corps);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return System.Net.WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    private static async Task<byte[]> ExporterAsync(HttpClient client, string requete = "periode=30j")
    {
        var r = await client.GetAsync("/Administration/Journal?handler=Export&" + requete);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await r.Content.ReadAsByteArrayAsync();
    }

    [Fact]
    public async Task Le_journal_propose_l_export_xml_signe_et_la_verification()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u.Client(RolesApi.Administrateur), "/Administration/Journal");
        Assert.Contains("handler=Export", html);
        Assert.Contains("Exporter (XML signé)", html);
        Assert.Contains("/Administration/VerifierExport", html);
        Assert.DoesNotContain("handler=Csv", html);
    }

    [Fact]
    public async Task L_export_livre_le_fichier_xml_de_l_api_avec_ses_filtres()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Administrateur);

        var r = await client.GetAsync("/Administration/Journal?handler=Export&periode=30j&filtre=sensibles");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("application/xml", r.Content.Headers.ContentType!.ToString());
        Assert.Equal("attachment", r.Content.Headers.ContentDisposition!.DispositionType);
        Assert.EndsWith(".xml", r.Content.Headers.ContentDisposition.FileName!.Trim('"'));
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        var xml = await r.Content.ReadAsStringAsync();
        Assert.StartsWith("<ExportAudit", xml.TrimStart('\uFEFF').Replace("<?xml version=\"1.0\" encoding=\"utf-8\"?>", "").TrimStart());
        Assert.DoesNotContain("<Sensible>false</Sensible>", xml); // le filtre « sensibles » est appliqué à l'export
        Assert.Contains("<Empreinte Algorithme=\"SHA-256\">", xml);
    }

    [Fact]
    public async Task L_export_reste_interdit_aux_autres_roles()
    {
        await using var u = new UsineBackOffice();
        var r = await u.Client(RolesApi.Comptable).GetAsync("/Administration/Journal?handler=Export");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var v = await u.Client(RolesApi.Comptable).GetAsync("/Administration/VerifierExport");
        Assert.Equal(HttpStatusCode.Redirect, v.StatusCode);
    }

    [Fact]
    public async Task Le_fichier_exporte_est_donne_a_l_administrateur_exactement_comme_l_api_l_a_produit()
    {
        var voulu = Encoding.UTF8.GetBytes("<ExportAudit Depuis=\"d\" Jusqua=\"j\">\r\n    <Empreinte Algorithme=\"SHA-256\">00</Empreinte>   \r\n</ExportAudit>\r\n\r\n");
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IAdministrationApi>(new ApiExport(voulu)));

        var recu = await ExporterAsync(u.Client(RolesApi.Administrateur));

        Assert.Equal(voulu, recu);
    }

    [Fact]
    public async Task Une_panne_de_l_api_a_l_export_ramene_au_journal()
    {
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IAdministrationApi>(new ApiExport(null)));
        var r = await u.Client(RolesApi.Administrateur).GetAsync("/Administration/Journal?handler=Export&periode=30j");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Administration/Journal", r.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task L_ecran_de_verification_demande_un_fichier()
    {
        await using var u = new UsineBackOffice();
        var html = await PageAsync(u.Client(RolesApi.Administrateur), "/Administration/VerifierExport");
        Assert.Contains("Vérifier un export", html);
        Assert.Contains("enctype=\"multipart/form-data\"", html);
        Assert.Contains("type=\"file\"", html);
        Assert.Contains("50 Mo au plus", html);
    }

    [Fact]
    public async Task Un_export_non_modifie_est_declare_integre_avec_date_et_auteur()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Administrateur);
        var export = await ExporterAsync(client);

        var html = await VerifierAsync(client, export);

        Assert.Contains("Export intègre", html);
        Assert.Contains("Exporté par", html);
        Assert.Contains("admin", html);
        Assert.DoesNotContain("Aucun export enregistré", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Un_export_modifie_est_declare_modifie()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Administrateur);
        var export = Encoding.UTF8.GetString(await ExporterAsync(client, "periode=30j&filtre=sensibles"));

        var html = await VerifierAsync(client, Encoding.UTF8.GetBytes(export.Replace("<Sensible>true</Sensible>", "<Sensible>false</Sensible>")));

        Assert.Contains("Export modifié", html);
        Assert.DoesNotContain("Export intègre", html);
    }

    [Fact]
    public async Task Un_export_inconnu_de_l_api_est_declare_inconnu()
    {
        await using var u = new UsineBackOffice();
        var autre = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(
            await new FakeAdministrationApi(Options.Create(new DemoOptions()), TimeProvider.System)
                .ExporterAuditAsync(new RechercheAudit(PeriodeAudit.SeptJours, FiltreAudit.Tous, null, 1, 20), default) is { } e ? e.Contenu : []));

        var html = await VerifierAsync(u.Client(RolesApi.Administrateur), autre);

        Assert.Contains("Export inconnu", html);
        Assert.Contains("Aucun export enregistré", html);
    }

    [Fact]
    public async Task Un_fichier_qui_n_est_pas_un_export_affiche_le_detail_de_l_api()
    {
        await using var u = new UsineBackOffice();
        var html = await VerifierAsync(u.Client(RolesApi.Administrateur), Encoding.UTF8.GetBytes("<Autre/>"));
        Assert.Contains("Ce fichier n'est pas un export du journal d'audit.", html);
        Assert.DoesNotContain("Export intègre", html);
    }

    [Fact]
    public async Task Un_fichier_vide_est_refuse_sans_appeler_l_api()
    {
        await using var u = new UsineBackOffice();
        var html = await VerifierAsync(u.Client(RolesApi.Administrateur), []);
        Assert.Contains(VueVerificationExport.MessageFichierVide, html);
    }

    [Fact]
    public async Task Un_fichier_trop_volumineux_est_refuse_sans_appeler_l_api()
    {
        await using var u = new UsineBackOffice();
        var html = await VerifierAsync(u.Client(RolesApi.Administrateur), new byte[IAdministrationApi.TailleMaxVerification + 1]);
        Assert.Contains(VueVerificationExport.MessageFichierTropGros, html);
    }

    [Fact]
    public async Task La_verification_exige_le_jeton_antiforgery()
    {
        await using var u = new UsineBackOffice();
        var corps = new MultipartFormDataContent { { new ByteArrayContent([1]), "fichier", "export.xml" } };
        var r = await u.Client(RolesApi.Administrateur).PostAsync("/Administration/VerifierExport", corps);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Une_panne_de_l_api_a_la_verification_affiche_une_erreur_avec_reference()
    {
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IAdministrationApi>(new ApiExport(null)));
        var html = await VerifierAsync(u.Client(RolesApi.Administrateur), [1, 2, 3]);
        Assert.Contains("L'API Core ne répond pas", html);
        Assert.Contains("Référence de l'incident", html);
    }

    /// <summary>Renvoie des octets imposés ; null : l'API Core est en panne.</summary>
    private sealed class ApiExport(byte[]? octets) : IAdministrationApi
    {
        private static ApiCoreException Panne() => new(HttpStatusCode.ServiceUnavailable, "L'API Core a répondu 503.");

        public Task<ExportAudit> ExporterAuditAsync(RechercheAudit recherche, CancellationToken ct) =>
            octets is null ? throw Panne() : Task.FromResult(new ExportAudit("audit-test.xml", octets));
        public Task<VerificationExport> VerifierExportAsync(byte[] fichier, CancellationToken ct) => throw Panne();

        public Task<StatistiquesAdmin> LireStatistiquesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<SessionOuverte>> ListerSessionsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IssueFermetureSession> FermerSessionAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IssueRevocationSessions> RevoquerSessionsAsync(Guid employeId, CancellationToken ct) => throw new NotSupportedException();
        public Task<EchecsConnexion> ListerEchecsConnexionAsync(DateTimeOffset depuis, CancellationToken ct) => throw new NotSupportedException();
        public Task<ConnexionsEmployes> LireConnexionsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<PageAudit> RechercherAuditAsync(RechercheAudit recherche, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ParametreBanque>> LireParametresAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
