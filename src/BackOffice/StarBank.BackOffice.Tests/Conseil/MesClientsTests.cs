using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Conseil;

/// <summary>Lecture des paramètres de l'adresse et mise en forme de la liste.</summary>
public class MesClientsValidationTests
{
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 15, 16, 49, 0, TimeSpan.Zero); // 17:49 à l'agence

    [Theory]
    [InlineData("tous", FiltreClients.Tous)]
    [InlineData("particuliers", FiltreClients.Particuliers)]
    [InlineData("professionnels", FiltreClients.Professionnels)]
    [InlineData("actif", FiltreClients.AccesActif)]
    [InlineData("gele", FiltreClients.AccesGele)]
    [InlineData("sans", FiltreClients.SansAcces)]
    [InlineData(null, FiltreClients.Tous)]
    [InlineData("GELE", FiltreClients.Tous)]
    [InlineData("4", FiltreClients.Tous)]
    [InlineData("<script>", FiltreClients.Tous)]
    public void Filtre_lu_strictement(string? code, FiltreClients attendu) => Assert.Equal(attendu, VueMesClients.LireFiltre(code));

    [Theory]
    [InlineData("  bello  ", "bello")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Recherche_nettoyee(string? brut, string? attendu) => Assert.Equal(attendu, VueMesClients.NettoyerRecherche(brut));

    [Fact]
    public void Recherche_limitee_a_100_caracteres()
    {
        var r = VueMesClients.NettoyerRecherche(new string('a', 300));
        Assert.Equal(VueMesClients.LongueurMaxRecherche, r!.Length);
    }

    [Fact]
    public void Adresse_sans_les_valeurs_par_defaut_et_encodee()
    {
        Assert.Equal("/Conseil/Clients", VueMesClients.Adresse(FiltreClients.Tous, null, 1));
        Assert.Equal("/Conseil/Clients?p=3", VueMesClients.Adresse(FiltreClients.Tous, null, 3));
        Assert.Equal("/Conseil/Clients?filtre=gele&q=Houngbo%20%26%20Fils&p=2", VueMesClients.Adresse(FiltreClients.AccesGele, "Houngbo & Fils", 2));
    }

    [Fact]
    public void Derniere_operation_relative_au_jour()
    {
        Assert.Equal("Aujourd'hui · 13:02", Format.JourEtHeure(new DateTimeOffset(2026, 12, 15, 12, 2, 0, TimeSpan.Zero), Maintenant));
        Assert.Equal("Hier · 16:40", Format.JourEtHeure(new DateTimeOffset(2026, 12, 14, 16, 40, 0, TimeSpan.FromHours(1)), Maintenant));
        Assert.Equal("08/12 · 09:12", Format.JourEtHeure(new DateTimeOffset(2026, 12, 8, 9, 12, 0, TimeSpan.FromHours(1)), Maintenant));
        Assert.Equal("28/11/2025 · 08:47", Format.JourEtHeure(new DateTimeOffset(2025, 11, 28, 8, 47, 0, TimeSpan.FromHours(1)), Maintenant));
        // 23:30 UTC le 14 = 00:30 le 15 à l'agence : aujourd'hui, pas hier.
        Assert.Equal("Aujourd'hui · 00:30", Format.JourEtHeure(new DateTimeOffset(2026, 12, 14, 23, 30, 0, TimeSpan.Zero), Maintenant));
    }

    [Theory]
    [InlineData(AccesEnLigne.Actif, "Actif", StatutPastille.Ok)]
    [InlineData(AccesEnLigne.Gele, "Gelé", StatutPastille.Erreur)]
    [InlineData(AccesEnLigne.SansAcces, "Sans accès", StatutPastille.Contour)]
    public void Ligne_de_client(AccesEnLigne acces, string libelle, StatutPastille pastille)
    {
        var id = Guid.NewGuid();
        var l = VueMesClients.Ligne(new ClientResume(id, "", "Pharmacie Les Cocotiers", TypeClient.Professionnel, "CLI-000012", 3,
            18_920_000m, acces, null), Maintenant);
        Assert.Equal("Pharmacie Les Cocotiers", l.Nom);
        Assert.Equal("Professionnel", l.Type);
        Assert.Equal("18 920 000 F", l.Encours);
        Assert.Equal((libelle, pastille), (l.Acces, l.Pastille));
        Assert.Equal("—", l.DerniereOperation);
    }

    private static PortefeuilleClients Resultat(int total, int page, int nombre) =>
        new(new ResumePortefeuille(248, 12, 412_800_000m, 4.2m, 18, 11, 191, 3),
            Enumerable.Range(0, nombre).Select(i => new ClientResume(Guid.NewGuid(), "A", "B" + i, TypeClient.Particulier, $"CLI-{i:D6}", 1, 1000, AccesEnLigne.Actif, Maintenant)).ToList(),
            total, page, 8);

    [Fact]
    public void Decompte_et_pagination()
    {
        var tous = VueMesClients.Depuis(Resultat(248, 1, 8), FiltreClients.Tous, null, Maintenant);
        Assert.Equal("Affichage 1 – 8 sur 248 clients", tous.Decompte);
        Assert.Equal(31, tous.Pagination!.NombrePages);
        Assert.Equal("Tous · 248", tous.Filtres[0].Libelle);
        Assert.True(tous.Filtres[0].Actif);
        Assert.Equal(["CLIENTS", "ENCOURS", "COMPTES OUVERTS CE MOIS", "ACCÈS EN LIGNE ACTIFS"], tous.Kpis.Select(k => k.Libelle));
        Assert.Equal("dont 12 nouveaux ce mois", tous.Kpis[0].Sous);
        Assert.Equal("+4,2 % par mois", tous.Kpis[1].Sous);
        Assert.Equal(("3 demandes à traiter", TendanceKpi.Alerte), (tous.Kpis[3].Sous, tous.Kpis[3].Tendance));

        var derniere = VueMesClients.Depuis(Resultat(248, 31, 8), FiltreClients.Tous, null, Maintenant);
        Assert.Equal("Affichage 241 – 248 sur 248 clients", derniere.Decompte);

        var gele = VueMesClients.Depuis(Resultat(9, 2, 1), FiltreClients.AccesGele, null, Maintenant);
        Assert.Equal("Affichage 9 – 9 sur 9 clients correspondants", gele.Decompte);
        Assert.Equal("/Conseil/Clients?filtre=gele&p=3", gele.Pagination!.Url(3));

        var un = VueMesClients.Depuis(Resultat(1, 1, 1), FiltreClients.Tous, "houenou", Maintenant);
        Assert.Equal("Affichage 1 – 1 sur 1 client correspondant", un.Decompte);

        var aucun = VueMesClients.Depuis(Resultat(0, 1, 0), FiltreClients.Tous, "zzz", Maintenant);
        Assert.Equal("0 client correspondant", aucun.Decompte);
        Assert.Null(aucun.Pagination);
    }
}

/// <summary>Cohérence du portefeuille de démonstration avec les chiffres clés.</summary>
public class FakeClientsApiTests
{
    private static readonly FakeClientsApi Api = new(Options.Create(new DemoOptions()), TimeProvider.System);

    private static Task<PortefeuilleClients> Lister(FiltreClients f = FiltreClients.Tous, string? q = null, int page = 1, int taille = 100) =>
        Api.ListerPortefeuilleAsync(Guid.NewGuid(), new RechercheClients(f, q, page, taille), CancellationToken.None);

    private static async Task<List<ClientResume>> Tous()
    {
        var tous = new List<ClientResume>();
        for (var p = 1; p <= 3; p++) tous.AddRange((await Lister(page: p)).Clients);
        return tous;
    }

    [Fact]
    public async Task Totaux_coherents_avec_les_chiffres_cles()
    {
        var tous = await Tous();
        Assert.Equal(FakeClientsApi.NombreClients, tous.Count);
        Assert.Equal(FakeClientsApi.EncoursTotal, tous.Sum(c => c.Encours));
        Assert.Equal(FakeClientsApi.AccesActifs, tous.Count(c => c.Acces == AccesEnLigne.Actif));
        Assert.Equal(tous.Count, tous.Select(c => c.NumeroClient).Distinct().Count());
        Assert.Equal(tous.Count, tous.Select(c => c.Id).Distinct().Count());
        Assert.All(tous, c => Assert.True(c.Encours >= 0));
    }

    [Fact]
    public async Task Les_clients_de_demonstration_en_tete()
    {
        var page = await Lister(taille: 8);
        Assert.Equal(["Akpédjé Houénou", "Koffi Dossou", "Rachidatou Bello", "Sèna Agbokou", "Florent Ahouansou",
            "Nafissatou Saka", "Ghislain Zinsou", "Mireille Tossou"], page.Clients.Select(c => c.NomComplet));
        Assert.Equal(31, (int)Math.Ceiling(page.Total / 8.0));
    }

    [Theory]
    [InlineData("houenou", "Akpédjé Houénou")]
    [InlineData("HOUÉNOU", "Akpédjé Houénou")]
    [InlineData("CLI-000245", "Rachidatou Bello")]
    [InlineData("000245", "Rachidatou Bello")]
    public async Task Recherche_par_nom_sans_accents_ni_casse_ou_par_numero(string q, string attendu)
    {
        var r = await Lister(q: q);
        Assert.Contains(r.Clients, c => c.NomComplet == attendu);
    }

    [Fact]
    public async Task Filtres_et_page_trop_grande()
    {
        var gele = await Lister(FiltreClients.AccesGele);
        Assert.All(gele.Clients, c => Assert.Equal(AccesEnLigne.Gele, c.Acces));
        Assert.Equal(9, gele.Total);
        var pro = await Lister(FiltreClients.Professionnels);
        Assert.All(pro.Clients, c => Assert.Equal(TypeClient.Professionnel, c.Type));
        var part = await Lister(FiltreClients.Particuliers);
        Assert.Equal(FakeClientsApi.NombreClients, pro.Total + part.Total);

        var loin = await Lister(page: 999, taille: 8);
        Assert.Equal(31, loin.Page);
        Assert.Equal(8, loin.Clients.Count);
        Assert.Equal(1, (await Lister(page: -5)).Page);
    }
}

/// <summary>Remplace le portefeuille factice : enregistre les appels.</summary>
public sealed class ClientsEspion : IClientsApi
{
    private readonly FakeClientsApi _donnees = new(Options.Create(new DemoOptions()), TimeProvider.System);
    public List<(Guid Conseiller, RechercheClients Recherche)> Appels { get; } = [];

    public Task<PortefeuilleClients> ListerPortefeuilleAsync(Guid conseillerId, RechercheClients recherche, CancellationToken ct)
    {
        lock (Appels) Appels.Add((conseillerId, recherche));
        return _donnees.ListerPortefeuilleAsync(conseillerId, recherche, ct);
    }

    public Task<int> DemandesAccesEnAttenteAsync(Guid conseillerId, CancellationToken ct) => Task.FromResult(3);

    public Task<FicheClient?> LireFicheAsync(Acteur conseiller, Guid clientId, CancellationToken ct) =>
        _donnees.LireFicheAsync(conseiller, clientId, ct);

    public Task<ResultatAcces> ChangerAccesEnLigneAsync(Acteur conseiller, Guid clientId, DecisionAcces decision, string motif, CancellationToken ct) =>
        _donnees.ChangerAccesEnLigneAsync(conseiller, clientId, decision, motif, ct);

    public Task<ResultatOuverture> OuvrirCompteAsync(Acteur conseiller, DemandeOuverture demande, CancellationToken ct) =>
        _donnees.OuvrirCompteAsync(conseiller, demande, ct);

    public Task<ResultatCreationClient> CreerClientAsync(Acteur conseiller, DemandeClient demande, CancellationToken ct) =>
        _donnees.CreerClientAsync(conseiller, demande, ct);

    public Task<PortefeuilleComptes> ListerComptesAsync(Guid conseillerId, RechercheComptes recherche, CancellationToken ct) =>
        _donnees.ListerComptesAsync(conseillerId, recherche, ct);

    public Task<ResultatVirement> VirerAsync(Acteur conseiller, DemandeVirement demande, CancellationToken ct) => throw new NotSupportedException();
    public Task<DetailCompte?> LireCompteAsync(Acteur conseiller, string numero, CancellationToken ct) =>
        _donnees.LireCompteAsync(conseiller, numero, ct);

    public Task<PortefeuilleAcces> ListerAccesAsync(Guid conseillerId, RechercheAcces recherche, CancellationToken ct) =>
        _donnees.ListerAccesAsync(conseillerId, recherche, ct);

    public Task<ResultatAcces> TraiterDemandeAccesAsync(Acteur conseiller, Guid demandeId, DecisionDemande decision, string motif, CancellationToken ct) =>
        _donnees.TraiterDemandeAccesAsync(conseiller, demandeId, decision, motif, ct);

    public Task<ResultatAcces> EnvoyerNouveauCodeAsync(Acteur conseiller, Guid clientId, CancellationToken ct) =>
        _donnees.EnvoyerNouveauCodeAsync(conseiller, clientId, ct);

    public Task<ResultatAcces> ChangerBlocageCompteAsync(Acteur conseiller, Guid compteId, DecisionCompte decision, string motif, CancellationToken ct) =>
        _donnees.ChangerBlocageCompteAsync(conseiller, compteId, decision, motif, ct);

    public Task<IssueDemandeAcces> CreerDemandeAccesAsync(Acteur conseiller, Guid clientId, CancellationToken ct) =>
        _donnees.CreerDemandeAccesAsync(conseiller, clientId, ct);

    public Task<ResultatAcces> ModifierCoordonneesAsync(Acteur conseiller, Guid clientId, CoordonneesClient coordonnees, string motif, CancellationToken ct) =>
        _donnees.ModifierCoordonneesAsync(conseiller, clientId, coordonnees, motif, ct);
}

public class MesClientsIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Url = "/Conseil/Clients";

    private static string Texte(string html) => WebUtility.HtmlDecode(html);

    private async Task<string> PageAsync(string url) => Texte(await usine.Client(RolesApi.Conseiller).GetStringAsync(url));

    private async Task<string> FragmentAsync(string url)
    {
        var requete = new HttpRequestMessage(HttpMethod.Get, url);
        requete.Headers.Add("HX-Request", "true");
        var reponse = await usine.Client(RolesApi.Conseiller).SendAsync(requete);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        return Texte(await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Le_conseiller_voit_son_portefeuille()
    {
        var reponse = await usine.Client(RolesApi.Conseiller).GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("HX-Request", reponse.Headers.Vary);
        var html = Texte(await reponse.Content.ReadAsStringAsync());

        Assert.Contains("<title>Mes clients · StarBank</title>", html);
        Assert.Contains("Le portefeuille dont vous êtes le conseiller référent.", html);
        Assert.Contains("Le portefeuille dont vous êtes le conseiller référent.", html);
        foreach (var t in new[] { "CLIENTS", "COMPTES OUVERTS CE MOIS", "dont 12 nouveaux ce mois", "+4,2 % par mois", "3 demandes à traiter" })
            Assert.Contains(t, html);
        Assert.Contains("value=\"tous\" checked=\"checked\"", html);
        Assert.Contains("Tous · 248", html);
        foreach (var f in new[] { "Particuliers", "Professionnels", "Accès actif", "Accès gelé", "Sans accès" })
            Assert.Contains($">{f}</label>", html);
        Assert.Contains("placeholder=\"Nom ou n° client…\"", html);
        Assert.Contains("Akpédjé Houénou", html);
        Assert.Contains("CLI-000231", html);
        Assert.Contains("href=\"/Conseil/Clients/3b0d6c1e-0000-4000-8000-000000000231\" class=\"ra tr\" aria-label=\"Ouvrir la fiche de Akpédjé Houénou\"", html);
        Assert.Contains("Affichage 1 – 8 sur 248 clients", html);
        Assert.Contains("aria-label=\"Page 31\"", html);
        Assert.Contains("href=\"/Conseil/Clients?p=2\"", html);
        Assert.Equal(8, Regex.Matches(html, "class=\"t-client\"").Count);
        Assert.Contains("<span class=\"sb-badge\">3</span>", html); // pastille « Accès en ligne »
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public async Task Filtre_acces_gele()
    {
        var html = await PageAsync(Url + "?filtre=gele");
        Assert.Contains("value=\"gele\" checked=\"checked\"", html);
        Assert.DoesNotContain("value=\"tous\" checked", html);
        Assert.Contains("Rachidatou Bello", html);
        Assert.DoesNotContain("Akpédjé Houénou", html);
        Assert.Contains("Affichage 1 – 8 sur 9 clients correspondants", html);
        Assert.Contains("href=\"/Conseil/Clients?filtre=gele&p=2\"", html);
    }

    [Fact]
    public async Task Une_requete_htmx_recoit_seulement_les_resultats()
    {
        var html = await FragmentAsync(Url + "?filtre=tous&q=houenou");
        Assert.DoesNotContain("<html", html);
        Assert.DoesNotContain("sb-kpis", html);
        Assert.DoesNotContain("q-clients", html); // le champ de recherche n'est pas remplacé
        Assert.Contains("Akpédjé Houénou", html);
        Assert.Contains("Affichage 1 – 1 sur 1 client correspondant", html);
        Assert.DoesNotContain("aria-label=\"Pagination\"", html);
    }

    [Fact]
    public async Task Recherche_sans_resultat()
    {
        var html = await FragmentAsync(Url + "?q=zzzz");
        Assert.Contains("Aucun client ne correspond", html);
        Assert.Contains("Vérifiez le nom ou le numéro, ou retirez un filtre.", html);
        Assert.Contains("0 client correspondant", html);
        Assert.DoesNotContain("class=\"t-client\"", html);
    }

    [Theory]
    [InlineData("?p=2", "Affichage 9 – 16 sur 248 clients")]
    [InlineData("?p=999", "Affichage 241 – 248 sur 248 clients")]
    [InlineData("?p=0", "Affichage 1 – 8 sur 248 clients")]
    [InlineData("?p=abc", "Affichage 1 – 8 sur 248 clients")]
    [InlineData("?page=5", "Affichage 1 – 8 sur 248 clients")]
    public async Task Pagination_cote_serveur(string requete, string decompte) =>
        Assert.Contains(decompte, await FragmentAsync(Url + requete));

    [Fact]
    public async Task Recherche_hostile_encodee_et_tronquee()
    {
        var brut = await usine.Client(RolesApi.Conseiller).GetStringAsync(Url + "?q=" + Uri.EscapeDataString("<script>alert(1)</script>"));
        Assert.DoesNotContain("<script>alert", brut);

        var html = await PageAsync(Url + "?q=" + new string('x', 300));
        Assert.Contains($"value=\"{new string('x', 100)}\"", html);
        Assert.DoesNotContain(new string('x', 101), html);
    }

    [Fact]
    public async Task Fonctionne_sans_javascript()
    {
        var html = await PageAsync(Url);
        Assert.Contains("<form method=\"get\" action=\"/Conseil/Clients\" hx-get=\"/Conseil/Clients\"", html);
        Assert.Contains("type=\"radio\" name=\"filtre\"", html);
        Assert.Contains("type=\"search\" name=\"q\"", html);
        Assert.Contains("<button type=\"submit\" class=\"rech-bouton tr\" aria-label=\"Lancer la recherche\">", html);
        Assert.Contains("hx-target=\"#resultats-clients\"", html);
    }

    [Fact]
    public async Task Un_visiteur_anonyme_est_renvoye_vers_la_connexion()
    {
        var reponse = await usine.Client().GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.StartsWith("/Connexion", reponse.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData(RolesApi.Comptable)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        var reponse = await usine.Client(role).GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/AccesRefuse", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task L_api_recoit_l_identifiant_du_conseiller_et_la_recherche()
    {
        await using var u = new UsineBackOffice();
        var espion = new ClientsEspion();
        u.Remplacements.Add(s => s.AddSingleton<IClientsApi>(espion));

        await u.Client(RolesApi.Conseiller).GetStringAsync(Url + "?filtre=sans&q=%20bello%20&p=2");
        var (conseiller, recherche) = Assert.Single(espion.Appels);
        Assert.Equal(AuthentificationTest.EmployeId, conseiller);
        Assert.Equal(new RechercheClients(FiltreClients.SansAcces, "bello", 2, VueMesClients.TaillePage), recherche);
    }

    [Fact]
    public async Task Etat_erreur_avec_reference_d_incident()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var reponse = await u.Client(RolesApi.Conseiller).GetAsync(Url + "?filtre=gele");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());

        Assert.Contains("role=\"alert\"", html);
        Assert.Contains("Impossible de charger vos clients", html);
        Assert.Contains("L'API Core ne répond pas (503). Vos données ne sont pas perdues.", html);
        Assert.Matches(new Regex("<span class=\"bandeau-err-ref\">INC-[0-9A-F]{4}-[0-9]{2}</span>"), html);
        Assert.Contains("href=\"/Conseil/Clients?filtre=gele\" class=\"bp tr\">Réessayer", html);
        Assert.Contains("indisponible", html);
        Assert.Contains("value=\"gele\" checked=\"checked\"", html); // les filtres restent utilisables
        Assert.DoesNotContain("<table", html);
    }
}
