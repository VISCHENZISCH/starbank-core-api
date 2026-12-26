using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Conseil;

/// <summary>Blocage et création de demande d'accès : client HTTP face à un faux serveur.</summary>
public class HttpBlocageEtDemandeTests
{
    private static readonly Acteur Moi = new(Guid.Parse("00000000-0000-4000-8000-0000000000a1"), "conseiller.02");
    private static readonly Guid Compte = Guid.Parse("00000000-0000-4000-8000-0000000000d1");
    private static readonly Guid Client = Guid.Parse("00000000-0000-4000-8000-0000000000c1");
    private const string Motif = "Soupçon de fraude signalé par le client.";

    private sealed class FauxServeur(HttpStatusCode statut, string corps) : HttpMessageHandler
    {
        public HttpRequestMessage? Requete { get; private set; }
        public string Corps { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            Requete = requete;
            Corps = requete.Content is null ? "" : await requete.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(statut) { Content = new StringContent(corps, Encoding.UTF8, "application/xml") };
        }
    }

    private static (HttpClientsApi Api, FauxServeur Serveur) Creer(HttpStatusCode statut, string xml = "")
    {
        var serveur = new FauxServeur(statut, xml);
        return (new HttpClientsApi(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }, TimeProvider.System), serveur);
    }

    private static string Probleme(int statut, string? code, string detail) =>
        $"""<problem xmlns="urn:ietf:rfc:7807"><title>Refus</title><status>{statut}</status><detail>{detail}</detail>{(code is null ? "" : $"<code>{code}</code>")}</problem>""";

    [Theory]
    [InlineData(DecisionCompte.Bloquer, "bloquer")]
    [InlineData(DecisionCompte.Debloquer, "debloquer")]
    public async Task Le_blocage_envoie_le_motif_a_la_route_du_compte(DecisionCompte decision, string route)
    {
        var (api, serveur) = Creer(HttpStatusCode.OK, "<Compte />");

        Assert.Equal(ResultatAcces.Fait, await api.ChangerBlocageCompteAsync(Moi, Compte, decision, Motif, default));

        Assert.Equal(HttpMethod.Post, serveur.Requete!.Method);
        Assert.Equal($"/api/comptes/{Compte}/{route}", serveur.Requete.RequestUri!.AbsolutePath);
        Assert.Contains($"<Motif>{Motif}</Motif>", serveur.Corps);
        Assert.Contains("<DecisionAcces>", serveur.Corps);
    }

    [Fact]
    public async Task Le_blocage_distingue_hors_portefeuille_et_sans_effet_et_remonte_le_reste()
    {
        Assert.Equal(ResultatAcces.Introuvable,
            await Creer(HttpStatusCode.NotFound, Probleme(404, null, "Compte introuvable.")).Api.ChangerBlocageCompteAsync(Moi, Compte, DecisionCompte.Bloquer, Motif, default));
        Assert.Equal(ResultatAcces.SansEffet,
            await Creer(HttpStatusCode.Conflict, Probleme(409, "SansEffet", "Ce compte est déjà bloqué.")).Api.ChangerBlocageCompteAsync(Moi, Compte, DecisionCompte.Bloquer, Motif, default));
        await Assert.ThrowsAsync<ApiCoreException>(() =>
            Creer(HttpStatusCode.InternalServerError, "<problem />").Api.ChangerBlocageCompteAsync(Moi, Compte, DecisionCompte.Bloquer, Motif, default));
        await Assert.ThrowsAsync<ApiCoreException>(() =>
            Creer(HttpStatusCode.Forbidden, Probleme(403, null, "Refus.")).Api.ChangerBlocageCompteAsync(Moi, Compte, DecisionCompte.Bloquer, Motif, default));
    }

    [Fact]
    public async Task La_demande_d_acces_est_envoyee_sans_corps()
    {
        var (api, serveur) = Creer(HttpStatusCode.Created, "<DemandeAccesCreee />");

        Assert.Equal(IssueDemandeAcces.Creee, await api.CreerDemandeAccesAsync(Moi, Client, default));

        Assert.Equal(HttpMethod.Post, serveur.Requete!.Method);
        Assert.Equal($"/api/clients/{Client}/demandes-acces", serveur.Requete.RequestUri!.AbsolutePath);
        Assert.Equal("", serveur.Corps);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, null, IssueDemandeAcces.Introuvable)]
    [InlineData(HttpStatusCode.Conflict, "AccesExistant", IssueDemandeAcces.AccesExistant)]
    [InlineData(HttpStatusCode.Conflict, "DemandeEnCours", IssueDemandeAcces.DemandeEnCours)]
    public async Task La_demande_d_acces_distingue_les_refus(HttpStatusCode statut, string? code, IssueDemandeAcces attendu) =>
        Assert.Equal(attendu, await Creer(statut, Probleme((int)statut, code, "Refus.")).Api.CreerDemandeAccesAsync(Moi, Client, default));

    [Fact]
    public async Task Un_autre_refus_de_la_demande_d_acces_reste_une_erreur_api()
    {
        await Assert.ThrowsAsync<ApiCoreException>(() =>
            Creer(HttpStatusCode.Conflict, Probleme(409, "Inconnu", "?")).Api.CreerDemandeAccesAsync(Moi, Client, default));
        await Assert.ThrowsAsync<ApiCoreException>(() =>
            Creer(HttpStatusCode.InternalServerError, "<problem />").Api.CreerDemandeAccesAsync(Moi, Client, default));
    }

    [Fact]
    public async Task L_identifiant_du_compte_est_lu_dans_la_fiche_et_le_detail()
    {
        var (api, _) = Creer(HttpStatusCode.OK,
            $"""
            <DetailCompte><Compte><Id>{Compte}</Id><Numero>CPT-0091</Numero><Type>Courant</Type><Solde>100</Solde><Statut>Bloque</Statut>
            <OuvertLe>2021-03-03</OuvertLe><ClientId>{Client}</ClientId></Compte>
            <Titulaire><Id>{Client}</Id><Nom>H</Nom><Type>Particulier</Type><NumeroClient>CLI-1</NumeroClient><NombreComptes>1</NombreComptes><Encours>0</Encours><Acces>Actif</Acces></Titulaire></DetailCompte>
            """);

        var detail = await api.LireCompteAsync(Moi, "CPT-0091", default);

        Assert.Equal(Compte, detail!.Compte.Id);
        Assert.Equal(StatutCompte.Bloque, detail.Compte.Statut);
    }
}

/// <summary>Démonstration : blocage de comptes et demandes d'accès créées en agence.</summary>
public class FakeBlocageEtDemandeTests
{
    private static readonly Acteur Moi = new(AuthentificationTest.EmployeId, "conseiller.02");
    private static readonly Guid Houenou = FakeClientsApi.IdDe(231);
    private static readonly Guid Cpt0091 = FakeClientsApi.IdCompte("CPT-0091");
    private const string Motif = "Soupçon de fraude signalé par le client.";

    private static FakeClientsApi Api() => new(Options.Create(new DemoOptions()), TimeProvider.System);

    [Fact]
    public async Task Les_comptes_ont_un_identifiant_stable_dans_la_fiche_et_le_detail()
    {
        var api = Api();
        var fiche = await api.LireFicheAsync(Moi, Houenou, default);
        var detail = await api.LireCompteAsync(Moi, "CPT-0091", default);

        Assert.Equal(Cpt0091, fiche!.Comptes.Single(c => c.Numero == "CPT-0091").Id);
        Assert.Equal(Cpt0091, detail!.Compte.Id);
    }

    [Fact]
    public async Task Bloquer_puis_debloquer_change_le_statut_et_tout_deuxieme_envoi_est_sans_effet()
    {
        var api = Api();

        Assert.Equal(ResultatAcces.Fait, await api.ChangerBlocageCompteAsync(Moi, Cpt0091, DecisionCompte.Bloquer, Motif, default));
        Assert.Equal(StatutCompte.Bloque, (await api.LireCompteAsync(Moi, "CPT-0091", default))!.Compte.Statut);
        Assert.Equal(ResultatAcces.SansEffet, await api.ChangerBlocageCompteAsync(Moi, Cpt0091, DecisionCompte.Bloquer, Motif, default));
        var fiche = await api.LireFicheAsync(Moi, Houenou, default);
        Assert.Equal(StatutCompte.Bloque, fiche!.Comptes.Single(c => c.Numero == "CPT-0091").Statut);
        Assert.Contains(fiche.Journal, j => j.Action == "Blocage du compte CPT-0091" && j.Sensible);

        Assert.Equal(ResultatAcces.Fait, await api.ChangerBlocageCompteAsync(Moi, Cpt0091, DecisionCompte.Debloquer, Motif, default));
        Assert.Equal(ResultatAcces.SansEffet, await api.ChangerBlocageCompteAsync(Moi, Cpt0091, DecisionCompte.Debloquer, Motif, default));
        Assert.Equal(StatutCompte.Actif, (await api.LireCompteAsync(Moi, "CPT-0091", default))!.Compte.Statut);
    }

    [Fact]
    public async Task Un_compte_inconnu_est_introuvable() =>
        Assert.Equal(ResultatAcces.Introuvable, await Api().ChangerBlocageCompteAsync(Moi, Guid.NewGuid(), DecisionCompte.Bloquer, Motif, default));

    private static async Task<Guid> ClientSansDemandeAsync(FakeClientsApi api)
    {
        var demandes = (await api.ListerAccesAsync(Guid.Empty, new RechercheAcces(FiltreAcces.Actifs, null, 1, 10), default)).Demandes.Select(d => d.Client.Id).ToHashSet();
        var sans = await api.ListerPortefeuilleAsync(Guid.Empty, new RechercheClients(FiltreClients.SansAcces, null, 1, 100), default);
        return sans.Clients.First(c => !demandes.Contains(c.Id)).Id;
    }

    [Fact]
    public async Task Une_demande_d_agence_apparait_dans_les_acces_puis_une_seconde_est_refusee()
    {
        var api = Api();
        var avant = await api.DemandesAccesEnAttenteAsync(Guid.Empty, default);
        var client = await ClientSansDemandeAsync(api);

        Assert.Equal(IssueDemandeAcces.Creee, await api.CreerDemandeAccesAsync(Moi, client, default));

        Assert.Equal(avant + 1, await api.DemandesAccesEnAttenteAsync(Guid.Empty, default));
        var demandes = (await api.ListerAccesAsync(Guid.Empty, new RechercheAcces(FiltreAcces.Actifs, null, 1, 10), default)).Demandes;
        var demande = Assert.Single(demandes, d => d.Client.Id == client);
        Assert.Equal("Agence", demande.Canal);
        Assert.Equal(IssueDemandeAcces.DemandeEnCours, await api.CreerDemandeAccesAsync(Moi, client, default));
        Assert.Contains((await api.LireFicheAsync(Moi, client, default))!.Journal, j => j.Action.StartsWith("Demande d'accès en ligne créée"));

        // Refusée, elle sort de la liste et le client peut en redéposer une.
        Assert.Equal(ResultatAcces.Fait, await api.TraiterDemandeAccesAsync(Moi, demande.Id, DecisionDemande.Refuser, Motif, default));
        Assert.Equal(avant, await api.DemandesAccesEnAttenteAsync(Guid.Empty, default));
        Assert.Equal(IssueDemandeAcces.Creee, await api.CreerDemandeAccesAsync(Moi, client, default));
    }

    [Fact]
    public async Task Une_demande_d_agence_activee_donne_un_acces_et_ferme_la_porte_a_une_autre_demande()
    {
        var api = Api();
        var client = await ClientSansDemandeAsync(api);
        await api.CreerDemandeAccesAsync(Moi, client, default);
        var demande = (await api.ListerAccesAsync(Guid.Empty, new RechercheAcces(FiltreAcces.Actifs, null, 1, 10), default)).Demandes.Single(d => d.Client.Id == client);

        Assert.Equal(ResultatAcces.Fait, await api.TraiterDemandeAccesAsync(Moi, demande.Id, DecisionDemande.Activer, Motif, default));
        Assert.Equal(ResultatAcces.SansEffet, await api.TraiterDemandeAccesAsync(Moi, demande.Id, DecisionDemande.Activer, Motif, default));
        Assert.Equal(IssueDemandeAcces.AccesExistant, await api.CreerDemandeAccesAsync(Moi, client, default));
    }

    [Fact]
    public async Task Un_client_avec_acces_ou_inconnu_est_refuse()
    {
        var api = Api();
        Assert.Equal(IssueDemandeAcces.AccesExistant, await api.CreerDemandeAccesAsync(Moi, Houenou, default));
        Assert.Equal(IssueDemandeAcces.Introuvable, await api.CreerDemandeAccesAsync(Moi, Guid.NewGuid(), default));
    }
}

/// <summary>Pages Conseil : bloquer un compte depuis son détail, créer une demande d'accès depuis la fiche.</summary>
public class PagesBlocageEtDemandeTests
{
    private const string Detail = "/Conseil/Comptes/CPT-0091";
    private static readonly string Fiche = "/Conseil/Clients/" + FakeClientsApi.IdDe(231);
    private const string MotifValide = "Soupçon de fraude signalé par le client.";

    private static string Texte(string html) => WebUtility.HtmlDecode(html);

    private static async Task<HttpResponseMessage> BlocageAsync(HttpClient client, string decision, string motif, bool confirme = true, string numero = "CPT-0091")
    {
        var jeton = await Formulaires.JetonAsync(client, $"/Conseil/Comptes/{numero}");
        var champs = new List<(string, string)> { ("decision", decision), ("Motif", motif) };
        if (confirme) champs.Add(("Confirme", "true"));
        return await client.PostAsync($"/Conseil/Comptes/{numero}?handler=Blocage", Formulaires.Champs(jeton, [.. champs]));
    }

    [Fact]
    public async Task Le_detail_propose_de_bloquer_et_la_fenetre_demande_un_motif()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);

        var page = Texte(await client.GetStringAsync(Detail));
        Assert.Contains($"href=\"{Detail}?decision=bloquer\"", page);
        Assert.DoesNotContain("Débloquer le compte", page);

        var fenetre = Texte(await client.GetStringAsync(Detail + "?decision=bloquer"));
        Assert.Contains("Bloquer le compte", fenetre);
        Assert.Contains("Action sensible · journalisée", fenetre);
        Assert.Contains($"action=\"{Detail}?handler=Blocage\"", fenetre);
        Assert.Contains("name=\"decision\" value=\"bloquer\"", fenetre);
        Assert.Contains("name=\"Motif\"", fenetre);
        Assert.Contains("name=\"Confirme\"", fenetre);
        Assert.DoesNotContain(" style=\"", fenetre);
        // Débloquer un compte actif : pas de fenêtre.
        Assert.DoesNotContain("fenetre-blocage", Texte(await client.GetStringAsync(Detail + "?decision=debloquer")));
        Assert.DoesNotContain("fenetre-blocage", Texte(await client.GetStringAsync(Detail + "?decision=autre")));
    }

    [Fact]
    public async Task Bloquer_puis_debloquer_passe_par_le_motif_et_le_toast()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);

        var bloque = await BlocageAsync(client, "bloquer", "  " + MotifValide + "  ");
        Assert.Equal(HttpStatusCode.Redirect, bloque.StatusCode);
        Assert.Equal(Detail, bloque.Headers.Location!.OriginalString);
        var apres = Texte(await client.GetStringAsync(Detail));
        Assert.Contains("Compte bloqué · motif enregistré dans le journal d'audit", apres);
        Assert.Contains("Compte bloqué : aucune opération", apres);
        Assert.Contains($"href=\"{Detail}?decision=debloquer\"", apres);
        Assert.DoesNotContain($"?decision=bloquer\"", apres);

        // Double envoi : sans effet, et dit comme tel.
        var encore = await BlocageAsync(client, "bloquer", MotifValide);
        Assert.Equal(HttpStatusCode.Redirect, encore.StatusCode);
        Assert.Contains("Aucun changement : le compte était déjà bloqué.", Texte(await client.GetStringAsync(Detail)));

        var debloque = await BlocageAsync(client, "debloquer", "Vérifications terminées, compte rouvert.");
        Assert.Equal(HttpStatusCode.Redirect, debloque.StatusCode);
        var final = Texte(await client.GetStringAsync(Detail));
        Assert.Contains("Compte débloqué · motif enregistré dans le journal d'audit", final);
        Assert.Contains("Bloquer le compte", final);
        Assert.DoesNotContain("Compte bloqué : aucune opération", final);
    }

    [Theory]
    [InlineData("trop court", true, "champ-aide champ-aide--err")]
    [InlineData("", true, "aria-invalid=\"true\"")]
    [InlineData(MotifValide, false, "Cochez la case pour confirmer.")]
    public async Task Un_motif_invalide_ou_une_case_non_cochee_rouvre_la_fenetre_sans_bloquer(string motif, bool confirme, string attendu)
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);

        var reponse = await BlocageAsync(client, "bloquer", motif, confirme);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains(attendu, html);
        Assert.Contains("Bloquer le compte", html);
        Assert.DoesNotContain("Compte bloqué : aucune opération", Texte(await client.GetStringAsync(Detail)));
    }

    [Fact]
    public async Task Une_decision_inconnue_ou_un_compte_inconnu_est_refuse()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);
        Assert.Equal(HttpStatusCode.BadRequest, (await BlocageAsync(client, "supprimer", MotifValide)).StatusCode);

        var jeton = await Formulaires.JetonAsync(client, Detail);
        var inconnu = await client.PostAsync("/Conseil/Comptes/CPT-9999999?handler=Blocage",
            Formulaires.Champs(jeton, ("decision", "bloquer"), ("Motif", MotifValide), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.NotFound, inconnu.StatusCode);
    }

    [Fact]
    public async Task Le_blocage_exige_le_jeton_antiforgery_et_le_role_conseil()
    {
        await using var u = new UsineBackOffice();
        var sans = await u.Client(RolesApi.Conseiller).PostAsync(Detail + "?handler=Blocage",
            new FormUrlEncodedContent([new("decision", "bloquer"), new("Motif", MotifValide), new("Confirme", "true")]));
        Assert.Equal(HttpStatusCode.BadRequest, sans.StatusCode);

        foreach (var role in new[] { RolesApi.Comptable, RolesApi.Guichetier, RolesApi.RH })
        {
            var r = await u.Client(role).GetAsync(Detail + "?decision=bloquer");
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Equal("/AccesRefuse", r.Headers.Location!.OriginalString);
        }
    }

    [Fact]
    public async Task Une_panne_de_l_api_au_blocage_affiche_une_erreur_avec_reference_et_garde_le_motif()
    {
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IClientsApi>(new ClientsEnPanneAuBlocage()));
        var client = u.Client(RolesApi.Conseiller);

        var reponse = await BlocageAsync(client, "bloquer", MotifValide);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("L'API Core ne répond pas", html);
        Assert.Contains("Référence :", html);
        Assert.Matches($">\\s*{MotifValide}</textarea>", html);
    }

    /// <summary>Lit les comptes normalement mais l'API tombe au moment du blocage.</summary>
    private sealed class ClientsEnPanneAuBlocage : IClientsApi
    {
        private readonly ClientsEspion _donnees = new();
        public Task<PortefeuilleClients> ListerPortefeuilleAsync(Guid c, RechercheClients r, CancellationToken ct) => _donnees.ListerPortefeuilleAsync(c, r, ct);
        public Task<int> DemandesAccesEnAttenteAsync(Guid c, CancellationToken ct) => _donnees.DemandesAccesEnAttenteAsync(c, ct);
        public Task<FicheClient?> LireFicheAsync(Acteur a, Guid id, CancellationToken ct) => _donnees.LireFicheAsync(a, id, ct);
        public Task<ResultatAcces> ChangerAccesEnLigneAsync(Acteur a, Guid id, DecisionAcces d, string m, CancellationToken ct) => _donnees.ChangerAccesEnLigneAsync(a, id, d, m, ct);
        public Task<ResultatOuverture> OuvrirCompteAsync(Acteur a, DemandeOuverture d, CancellationToken ct) => _donnees.OuvrirCompteAsync(a, d, ct);
        public Task<ResultatCreationClient> CreerClientAsync(Acteur a, DemandeClient d, CancellationToken ct) => _donnees.CreerClientAsync(a, d, ct);
        public Task<PortefeuilleComptes> ListerComptesAsync(Guid c, RechercheComptes r, CancellationToken ct) => _donnees.ListerComptesAsync(c, r, ct);
        public Task<ResultatVirement> VirerAsync(Acteur conseiller, DemandeVirement demande, CancellationToken ct) => throw new NotSupportedException();
        public Task<DetailCompte?> LireCompteAsync(Acteur a, string n, CancellationToken ct) => _donnees.LireCompteAsync(a, n, ct);
        public Task<PortefeuilleAcces> ListerAccesAsync(Guid c, RechercheAcces r, CancellationToken ct) => _donnees.ListerAccesAsync(c, r, ct);
        public Task<ResultatAcces> TraiterDemandeAccesAsync(Acteur a, Guid id, DecisionDemande d, string m, CancellationToken ct) => _donnees.TraiterDemandeAccesAsync(a, id, d, m, ct);
        public Task<ResultatAcces> EnvoyerNouveauCodeAsync(Acteur a, Guid id, CancellationToken ct) => _donnees.EnvoyerNouveauCodeAsync(a, id, ct);
        public Task<ResultatAcces> ModifierCoordonneesAsync(Acteur a, Guid id, CoordonneesClient c, string m, CancellationToken ct) => _donnees.ModifierCoordonneesAsync(a, id, c, m, ct);
        public Task<ResultatAcces> ChangerBlocageCompteAsync(Acteur a, Guid id, DecisionCompte d, string m, CancellationToken ct) =>
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "L'API Core a répondu 503.");
        public Task<IssueDemandeAcces> CreerDemandeAccesAsync(Acteur a, Guid id, CancellationToken ct) =>
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "L'API Core a répondu 503.");
    }

    // ---------- Demande d'accès ----------

    /// <summary>Un client sans accès et sans demande en cours.</summary>
    private static async Task<(string Url, string Nom)> ClientSansAccesAsync()
    {
        var api = new FakeClientsApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var demandes = (await api.ListerAccesAsync(Guid.Empty, new RechercheAcces(FiltreAcces.Actifs, null, 1, 10), default)).Demandes.Select(d => d.Client.Id).ToHashSet();
        var c = (await api.ListerPortefeuilleAsync(Guid.Empty, new RechercheClients(FiltreClients.SansAcces, null, 1, 100), default)).Clients.First(x => !demandes.Contains(x.Id));
        return ("/Conseil/Clients/" + c.Id, c.NomComplet);
    }

    private static async Task<HttpResponseMessage> DemandeAsync(HttpClient client, string url, bool confirme = true)
    {
        var jeton = await Formulaires.JetonAsync(client, url);
        return await client.PostAsync(url + "?handler=Demande", confirme ? Formulaires.Champs(jeton, ("Confirme", "true")) : Formulaires.Champs(jeton));
    }

    [Fact]
    public async Task La_fiche_d_un_client_sans_acces_propose_de_creer_une_demande()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);
        var (url, _) = await ClientSansAccesAsync();

        var page = Texte(await client.GetStringAsync(url));
        Assert.Contains("Créer une demande d'accès", page);
        Assert.Contains($"href=\"{url}?fenetre=demande\"", page);

        var fenetre = Texte(await client.GetStringAsync(url + "?fenetre=demande"));
        Assert.Contains("Créer une demande d'accès", fenetre);
        Assert.Contains($"action=\"{url}?handler=Demande\"", fenetre);
        Assert.Contains("name=\"Confirme\"", fenetre);
        Assert.Contains("canal « Agence »", fenetre);
        Assert.DoesNotContain(" style=\"", fenetre);
    }

    [Fact]
    public async Task Un_client_avec_acces_n_a_ni_bouton_ni_fenetre_de_demande()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);

        Assert.DoesNotContain("Créer une demande d'accès", Texte(await client.GetStringAsync(Fiche)));
        Assert.DoesNotContain("fenetre-demande", Texte(await client.GetStringAsync(Fiche + "?fenetre=demande")));
    }

    [Fact]
    public async Task La_demande_creee_apparait_dans_les_acces_en_ligne()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);
        var (url, nom) = await ClientSansAccesAsync();
        Assert.DoesNotContain(nom, Texte(await client.GetStringAsync("/Conseil/AccesEnLigne")));

        var reponse = await DemandeAsync(client, url);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal(url, reponse.Headers.Location!.OriginalString);
        var fiche = Texte(await client.GetStringAsync(url));
        Assert.Contains("Demande d'accès créée · à traiter dans « Accès en ligne »", fiche);
        Assert.DoesNotContain("Créer une demande d'accès\"", fiche); // la fenêtre n'est plus ouverte
        var acces = Texte(await client.GetStringAsync("/Conseil/AccesEnLigne"));
        Assert.Contains(nom, acces);
        Assert.Contains("Agence", acces);

        // Deuxième envoi : message clair, pas de doublon.
        var encore = await DemandeAsync(client, url);
        Assert.Equal(HttpStatusCode.Redirect, encore.StatusCode);
        Assert.Contains("Aucune demande créée : une demande d'accès est déjà en cours pour ce client.", Texte(await client.GetStringAsync(url)));
    }

    [Fact]
    public async Task Une_demande_pour_un_client_qui_a_deja_un_acces_donne_un_message_clair()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);

        var reponse = await DemandeAsync(client, Fiche);

        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Contains("Aucune demande créée : ce client a déjà un accès en ligne.", Texte(await client.GetStringAsync(Fiche)));
    }

    [Fact]
    public async Task La_demande_exige_la_confirmation_et_un_client_connu()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);
        var (url, _) = await ClientSansAccesAsync();

        var sans = await DemandeAsync(client, url, confirme: false);
        Assert.Equal(HttpStatusCode.OK, sans.StatusCode);
        Assert.Contains("Cochez la case pour confirmer.", Texte(await sans.Content.ReadAsStringAsync()));
        Assert.DoesNotContain("Demande d'accès créée", Texte(await client.GetStringAsync(url)));

        var jeton = await Formulaires.JetonAsync(client, url);
        var inconnu = await client.PostAsync($"/Conseil/Clients/{Guid.NewGuid()}?handler=Demande", Formulaires.Champs(jeton, ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.NotFound, inconnu.StatusCode);

        var antiforgery = await client.PostAsync(url + "?handler=Demande", new FormUrlEncodedContent([new("Confirme", "true")]));
        Assert.Equal(HttpStatusCode.BadRequest, antiforgery.StatusCode);
    }

    [Fact]
    public async Task Une_panne_de_l_api_a_la_demande_affiche_une_erreur_avec_reference()
    {
        await using var u = new UsineBackOffice();
        u.Remplacements.Add(s => s.AddSingleton<IClientsApi>(new ClientsEnPanneAuBlocage()));
        var client = u.Client(RolesApi.Conseiller);
        var (url, _) = await ClientSansAccesAsync();

        var reponse = await DemandeAsync(client, url);

        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("L'API Core ne répond pas", html);
        Assert.Contains("Référence :", html);
    }
}
