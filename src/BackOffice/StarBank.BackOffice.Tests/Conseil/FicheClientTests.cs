using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Conseil;

/// <summary>Lecture des paramètres de l'adresse et mise en forme de la fiche.</summary>
public class FicheClientValidationTests
{
    private static readonly Guid Houenou = FakeClientsApi.IdDe(231);
    private static readonly Acteur Conseiller = new(AuthentificationTest.EmployeId, "conseiller.02");

    [Theory]
    [InlineData("toutes", FiltreOperations.Toutes)]
    [InlineData("credits", FiltreOperations.Credits)]
    [InlineData("debits", FiltreOperations.Debits)]
    [InlineData(null, FiltreOperations.Toutes)]
    [InlineData("DEBITS", FiltreOperations.Toutes)]
    [InlineData("<script>", FiltreOperations.Toutes)]
    public void Filtre_lu_strictement(string? code, FiltreOperations attendu) => Assert.Equal(attendu, VueFicheClient.LireFiltre(code));

    [Theory]
    [InlineData("geler", DecisionAcces.Geler)]
    [InlineData("reactiver", DecisionAcces.Reactiver)]
    [InlineData(null, null)]
    [InlineData("supprimer", null)]
    public void Decision_lue_strictement(string? code, DecisionAcces? attendu) => Assert.Equal(attendu, VueFicheClient.LireDecision(code));

    [Fact]
    public void Adresse_sans_les_valeurs_par_defaut()
    {
        Assert.Equal($"/Conseil/Clients/{Houenou}", VueFicheClient.Adresse(Houenou, FiltreOperations.Toutes));
        Assert.Equal($"/Conseil/Clients/{Houenou}?ops=debits", VueFicheClient.Adresse(Houenou, FiltreOperations.Debits));
        Assert.Equal($"/Conseil/Clients/{Houenou}?ops=credits&decision=geler", VueFicheClient.Adresse(Houenou, FiltreOperations.Credits, DecisionAcces.Geler));
    }

    [Theory]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("  Perte du téléphone  ", "Perte du téléphone")]
    public void Motif_nettoye(string? brut, string? attendu) => Assert.Equal(attendu, VueFicheClient.NettoyerMotif(brut));

    [Fact]
    public async Task Fiche_de_la_maquette_mise_en_forme()
    {
        var api = new FakeClientsApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var fiche = await api.LireFicheAsync(Conseiller, Houenou, CancellationToken.None);
        var vue = VueFicheClient.Depuis(fiche!, FiltreOperations.Toutes, DateTimeOffset.UtcNow);

        Assert.Equal("Akpédjé Houénou", vue.Nom);
        Assert.Equal("AH", vue.Initiales);
        Assert.Equal("CLI-000231", vue.Numero);
        Assert.Equal("Particulier · client depuis mars 2021", vue.SousTitre);
        Assert.Equal(["Accès en ligne actif", "Identité vérifiée"], vue.Pastilles.Select(p => p.Libelle));
        Assert.Equal("ENCOURS TOTAL · 2 COMPTES", vue.TitreEncours);
        Assert.Equal("4 734 300", vue.Encours);
        Assert.Equal(("Compte courant", "CPT-0091", "Actif · ouvert le 03/03/2021", "1 254 300 F"),
            (vue.Comptes[0].Libelle, vue.Comptes[0].Numero, vue.Comptes[0].Meta, vue.Comptes[0].Solde));
        Assert.Equal(("Épargne", "3 480 000 F"), (vue.Comptes[1].Libelle, vue.Comptes[1].Solde));
        Assert.Equal(("Virement reçu", "Aujourd'hui · 13:02", "+150 000 F", true),
            (vue.Operations[0].Libelle, vue.Operations[0].Quand, vue.Operations[0].Montant, vue.Operations[0].Credit));
        Assert.Equal("−20 000 F", vue.Operations[1].Montant);
        Assert.True(vue.PeutGeler);
        Assert.False(vue.PeutReactiver);
        Assert.Equal(["Activé le", "Dernière connexion", "Double authentification"], vue.DetailsAcces.Select(d => d.Terme));
        Assert.Equal("21/03/2021", vue.DetailsAcces[0].Valeur);

        // Coordonnées masquées : jamais le numéro ni l'adresse e-mail en clair.
        Assert.Equal("+229 01 •• •• 45 12", vue.Informations.Single(i => i.Terme == "Téléphone").Valeur);
        Assert.Equal("a.h•••••@mail.bj", vue.Informations.Single(i => i.Terme == "E-mail").Valeur);
        Assert.Equal("Vérifiée le 14/03/2021", vue.Informations.Single(i => i.Terme == "Pièce d'identité").Valeur);
        Assert.Equal("A. Hounkpè", vue.Informations.Single(i => i.Terme == "Conseiller référent").Valeur);

        Assert.Equal(FakeClientsApi.ActionConsultation, vue.Journal[0].Action);
        Assert.EndsWith(" · conseiller.02", vue.Journal[0].Meta);
    }

    [Fact]
    public async Task Filtre_des_operations()
    {
        var api = new FakeClientsApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var fiche = (await api.LireFicheAsync(Conseiller, Houenou, CancellationToken.None))!;
        var debits = VueFicheClient.Depuis(fiche, FiltreOperations.Debits, DateTimeOffset.UtcNow);
        Assert.NotEmpty(debits.Operations);
        Assert.All(debits.Operations, o => Assert.False(o.Credit));
        Assert.Equal([false, false, true], debits.Onglets.Select(o => o.Actif));
        var credits = VueFicheClient.Depuis(fiche, FiltreOperations.Credits, DateTimeOffset.UtcNow);
        Assert.All(credits.Operations, o => Assert.True(o.Credit));
        Assert.True(credits.Operations.Count <= VueFicheClient.OperationsAffichees);
    }
}

/// <summary>Fiches de démonstration : cohérence avec le portefeuille, gel et journal.</summary>
public class MessageErreurTests
{
    private static ProblemeApi Probleme(string? detail) => new("Refus", detail, new Dictionary<string, string>());

    [Fact]
    public void Un_refus_metier_montre_le_detail_de_l_api()
    {
        var e = new ApiCoreException(HttpStatusCode.UnprocessableEntity, "refus", probleme: Probleme(
            "Numéro de téléphone modifié il y a moins de 24 h : aucun code n'est envoyé avant le 23/12/2026 à 10h00."));

        Assert.Equal("Numéro de téléphone modifié il y a moins de 24 h : aucun code n'est envoyé avant le 23/12/2026 à 10h00. (422)",
            VueFicheClient.MessageErreur(e));
    }

    [Fact]
    public void Sans_detail_ou_hors_refus_metier_le_message_reste_generique()
    {
        Assert.Equal("L'API Core a refusé la demande (422). Vos données ne sont pas perdues.",
            VueFicheClient.MessageErreur(new ApiCoreException(HttpStatusCode.UnprocessableEntity, "refus", probleme: Probleme(null))));
        Assert.Equal("L'API Core a refusé la demande (409). Vos données ne sont pas perdues.",
            VueFicheClient.MessageErreur(new ApiCoreException(HttpStatusCode.Conflict, "conflit", probleme: Probleme("Déjà fait."))));
        Assert.Equal("L'API Core ne répond pas (503). Vos données ne sont pas perdues.",
            VueFicheClient.MessageErreur(new ApiCoreException(null, "réseau")));
    }
}

public class FakeFicheClientTests
{
    private static readonly Acteur Conseiller = new(AuthentificationTest.EmployeId, "conseiller.02");

    private static FakeClientsApi Api() => new(Options.Create(new DemoOptions()), TimeProvider.System);

    [Fact]
    public async Task Client_inconnu()
    {
        var api = Api();
        Assert.Null(await api.LireFicheAsync(Conseiller, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(ResultatAcces.Introuvable,
            await api.ChangerAccesEnLigneAsync(Conseiller, Guid.NewGuid(), DecisionAcces.Geler, "motif suffisamment long ici", CancellationToken.None));
    }

    [Fact]
    public async Task Chaque_fiche_est_coherente_avec_la_liste()
    {
        var api = Api();
        var page = await api.ListerPortefeuilleAsync(Guid.NewGuid(), new RechercheClients(FiltreClients.Tous, null, 1, 100), CancellationToken.None);
        foreach (var c in page.Clients)
        {
            var f = (await api.LireFicheAsync(Conseiller, c.Id, CancellationToken.None))!;
            Assert.Equal(c.NombreComptes, f.Comptes.Count);
            Assert.Equal(c.Encours, f.Comptes.Sum(x => x.Solde));
            Assert.Equal(c.Acces, f.Acces.Etat);
            Assert.Equal(f.Comptes.Count, f.Comptes.Select(x => x.Numero).Distinct().Count());
            Assert.Equal(f.Operations.OrderByDescending(o => o.Date), f.Operations);
            Assert.DoesNotContain('@', f.Coordonnees.Email[..1]);
        }
    }

    [Fact]
    public async Task Une_seule_consultation_par_quart_d_heure()
    {
        var api = Api();
        var id = FakeClientsApi.IdDe(172);
        await api.LireFicheAsync(Conseiller, id, CancellationToken.None);
        var f = (await api.LireFicheAsync(Conseiller, id, CancellationToken.None))!;
        Assert.Single(f.Journal, j => j.Action == FakeClientsApi.ActionConsultation);
    }

    [Fact]
    public async Task Gel_puis_reactivation()
    {
        var api = Api();
        var id = FakeClientsApi.IdDe(231);
        Assert.Equal(ResultatAcces.SansEffet, await api.ChangerAccesEnLigneAsync(Conseiller, id, DecisionAcces.Reactiver, "motif suffisamment long ici", CancellationToken.None));
        Assert.Equal(ResultatAcces.Fait, await api.ChangerAccesEnLigneAsync(Conseiller, id, DecisionAcces.Geler, "motif suffisamment long ici", CancellationToken.None));
        Assert.Equal(ResultatAcces.SansEffet, await api.ChangerAccesEnLigneAsync(Conseiller, id, DecisionAcces.Geler, "motif suffisamment long ici", CancellationToken.None));

        var f = (await api.LireFicheAsync(Conseiller, id, CancellationToken.None))!;
        Assert.Equal(AccesEnLigne.Gele, f.Acces.Etat);
        Assert.Contains(f.Journal, j => j.Action == "Gel de l'accès en ligne" && j.Sensible && j.Auteur == "conseiller.02");
        var liste = await api.ListerPortefeuilleAsync(Guid.NewGuid(), new RechercheClients(FiltreClients.AccesGele, "houenou", 1, 8), CancellationToken.None);
        Assert.Single(liste.Clients);

        Assert.Equal(ResultatAcces.Fait, await api.ChangerAccesEnLigneAsync(Conseiller, id, DecisionAcces.Reactiver, "motif suffisamment long ici", CancellationToken.None));
        Assert.Equal(AccesEnLigne.Actif, (await api.LireFicheAsync(Conseiller, id, CancellationToken.None))!.Acces.Etat);
    }
}

public class FicheClientIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private static readonly string Houenou = FakeClientsApi.IdDe(231).ToString();
    private static readonly string Bello = FakeClientsApi.IdDe(245).ToString(); // accès gelé
    private static readonly string Ahouansou = FakeClientsApi.IdDe(154).ToString(); // sans accès
    private static string Url(string id) => "/Conseil/Clients/" + id;

    private static string Texte(string html) => WebUtility.HtmlDecode(html);

    private async Task<string> PageAsync(string url)
    {
        var reponse = await usine.Client(RolesApi.Conseiller).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        return Texte(await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Le_conseiller_voit_la_fiche()
    {
        var html = await PageAsync(Url(Houenou));
        Assert.Contains("<title>Fiche client · StarBank</title>", html);
        Assert.Contains("<h1 class=\"sb-h1\">Akpédjé Houénou</h1>", html);
        foreach (var t in new[]
        {
            "CLI-000231", "Particulier · client depuis mars 2021", "Accès en ligne actif", "Identité vérifiée",
            "ENCOURS TOTAL · 2 COMPTES", "4 734 300", "CPT-0091", "CPT-0112", "1 254 300 F", "3 480 000 F",
            "Opérations récentes", "Virement reçu", "+150 000 F", "Geler l'accès", "Envoyer un nouveau code",
            "+229 01 •• •• 45 12", "a.h•••••@mail.bj", "Cotonou, Fidjrossè", "Vérifiée le 14/03/2021",
            "Journal de la fiche", "LECTURE SEULE · TOUTE ACTION EST TRACÉE", "A consulté la fiche",
        })
            Assert.Contains(t, html);
        Assert.DoesNotContain("97 45 45 12", html);
        Assert.DoesNotContain("a.houenou@", html);
        Assert.Contains("aria-label=\"Retour à mes clients\"", html);
        Assert.Contains($"href=\"/Conseil/Clients/{Houenou}?decision=geler\"", html);
        Assert.Contains("aria-current=\"page\"><svg", html); // « Mes clients » reste actif dans le menu
        Assert.DoesNotContain("role=\"dialog\"", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Fact]
    public async Task Acces_gele_et_sans_acces()
    {
        var gele = await PageAsync(Url(Bello));
        Assert.Contains("Accès en ligne gelé", gele);
        Assert.Contains("Réactiver l'accès", gele);
        Assert.DoesNotContain("Geler l'accès", gele);

        var sans = await PageAsync(Url(Ahouansou));
        Assert.Contains("Sans accès en ligne", sans);
        Assert.Contains("Aucun accès en ligne.", sans);
        Assert.DoesNotContain("Geler l'accès", sans);
        Assert.DoesNotContain("Réactiver l'accès", sans);
    }

    [Fact]
    public async Task Filtre_des_operations_en_htmx()
    {
        var requete = new HttpRequestMessage(HttpMethod.Get, Url(Houenou) + "?ops=debits");
        requete.Headers.Add("HX-Request", "true");
        requete.Headers.Add("HX-Target", "operations-fiche");
        var reponse = await usine.Client(RolesApi.Conseiller).SendAsync(requete);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("HX-Request", reponse.Headers.Vary);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.DoesNotContain("<html", html);
        Assert.DoesNotContain("Journal de la fiche", html);
        Assert.Contains("Retrait guichet", html);
        Assert.DoesNotContain("Virement reçu", html);

        // Sans JavaScript, le même lien rend la page entière, filtre actif.
        var page = await PageAsync(Url(Houenou) + "?ops=debits");
        Assert.Contains($"href=\"/Conseil/Clients/{Houenou}?ops=debits\" hx-get=\"/Conseil/Clients/{Houenou}?ops=debits\" class=\"seg-btn\" aria-current=\"true\">Débits", page);
        Assert.DoesNotContain("+150 000 F", page);
    }

    [Theory]
    [InlineData("3b0d6c1e-0000-4000-8000-000000099999")]
    [InlineData("pas-un-guid")]
    public async Task Client_inconnu_404(string id)
    {
        var reponse = await usine.Client(RolesApi.Conseiller).GetAsync(Url(id));
        Assert.Equal(HttpStatusCode.NotFound, reponse.StatusCode);
    }

    [Fact]
    public async Task Un_visiteur_anonyme_est_renvoye_vers_la_connexion()
    {
        var reponse = await usine.Client().GetAsync(Url(Houenou));
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.StartsWith("/Connexion", reponse.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData(RolesApi.Comptable)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        var reponse = await usine.Client(role).GetAsync(Url(Houenou));
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/AccesRefuse", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Fenetre_de_gel_rendue_par_le_serveur()
    {
        var html = await PageAsync(Url(Houenou) + "?decision=geler");
        Assert.Contains("role=\"dialog\" aria-modal=\"true\"", html);
        Assert.Contains("Geler l'accès en ligne", html);
        Assert.Contains("ACTION SENSIBLE · JOURNALISÉE", html);
        Assert.Contains($"action=\"/Conseil/Clients/{Houenou}?handler=Acces\"", html);
        Assert.Contains("name=\"decision\" value=\"geler\"", html);
        Assert.Contains("Je confirme le gel de l'accès en ligne de Akpédjé Houénou", html);
        Assert.Contains($"data-sb-fermer=\"/Conseil/Clients/{Houenou}\"", html);

        // Une décision sans objet n'ouvre rien : on ne réactive pas un accès actif.
        Assert.DoesNotContain("role=\"dialog\"", await PageAsync(Url(Houenou) + "?decision=reactiver"));
        Assert.DoesNotContain("role=\"dialog\"", await PageAsync(Url(Houenou) + "?decision=supprimer"));
    }

    [Fact]
    public async Task Le_gel_exige_le_jeton_antiforgery()
    {
        var reponse = await usine.Client(RolesApi.Conseiller).PostAsync(Url(Houenou) + "?handler=Acces",
            new FormUrlEncodedContent([new("decision", "geler"), new("Motif", "Perte du téléphone signalée à l'agence"), new("Confirme", "true")]));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Motif_trop_court_et_case_non_cochee()
    {
        var client = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(client, Url(Houenou) + "?decision=geler");
        var reponse = await client.PostAsync(Url(Houenou) + "?handler=Acces",
            Formulaires.Champs(jeton, ("decision", "geler"), ("Motif", "trop court")));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("role=\"dialog\"", html);
        Assert.Contains("aria-invalid=\"true\"", html);
        Assert.Contains("champ-aide champ-aide--err", html);
        Assert.Matches(">\\s*trop court</textarea>", html); // la saisie est conservée
        Assert.Contains("Cochez la case pour confirmer.", html);
        Assert.Contains("Accès en ligne actif", html); // rien n'a changé
    }

    [Fact]
    public async Task Gel_confirme_puis_reactivation()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(client, Url(Houenou));

        var gel = await client.PostAsync(Url(Houenou) + "?handler=Acces",
            Formulaires.Champs(jeton, ("decision", "geler"), ("ops", "debits"), ("Motif", "  Perte du téléphone signalée à l'agence  "), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, gel.StatusCode);
        Assert.Equal(Url(Houenou) + "?ops=debits", gel.Headers.Location!.OriginalString);

        var html = Texte(await client.GetStringAsync(Url(Houenou)));
        Assert.Contains("Accès en ligne gelé · motif enregistré dans le journal d'audit", html); // notification
        Assert.Contains("Accès en ligne gelé", html);
        Assert.Contains("Gel de l'accès en ligne", html);
        Assert.Contains("journal-point journal-point--err", html);
        Assert.Contains("Réactiver l'accès", html);
        Assert.Contains("Gelé</span>", Texte(await client.GetStringAsync("/Conseil/Clients?q=houenou")));

        // Deuxième gel du même accès (double envoi) : sans effet, et dit comme tel.
        var encore = await client.PostAsync(Url(Houenou) + "?handler=Acces",
            Formulaires.Champs(jeton, ("decision", "geler"), ("Motif", "Perte du téléphone signalée à l'agence"), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, encore.StatusCode);

        var reactivation = await client.PostAsync(Url(Houenou) + "?handler=Acces",
            Formulaires.Champs(jeton, ("decision", "reactiver"), ("Motif", "Téléphone retrouvé, identité vérifiée au guichet"), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, reactivation.StatusCode);
        var apres = Texte(await client.GetStringAsync(Url(Houenou)));
        Assert.Contains("Accès en ligne réactivé · motif enregistré dans le journal d'audit", apres);
        Assert.Contains("Accès en ligne actif", apres);
        Assert.Contains("Réactivation de l'accès en ligne", apres);
    }

    [Fact]
    public async Task Decision_inconnue_400()
    {
        var client = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(client, Url(Houenou));
        var reponse = await client.PostAsync(Url(Houenou) + "?handler=Acces",
            Formulaires.Champs(jeton, ("decision", "supprimer"), ("Motif", "Perte du téléphone signalée à l'agence"), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Etat_erreur_avec_reference_d_incident()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var reponse = await u.Client(RolesApi.Conseiller).GetAsync(Url(Houenou) + "?ops=credits");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("Impossible de charger la fiche", html);
        Assert.Contains("L'API Core ne répond pas (503). Vos données ne sont pas perdues.", html);
        Assert.Matches(new Regex("<span class=\"bandeau-err-ref\">INC-[0-9A-F]{4}-[0-9]{2}</span>"), html);
        Assert.Contains($"href=\"/Conseil/Clients/{Houenou}?ops=credits\" class=\"bp tr\">Réessayer", html);
    }
}
