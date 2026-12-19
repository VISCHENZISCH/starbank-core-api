using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Conseil;

/// <summary>Lecture de la saisie, validation et mise en forme de l'ouverture.</summary>
public class OuvertureCompteValidationTests
{
    private static readonly Guid Houenou = FakeClientsApi.IdDe(231);
    private static readonly Acteur Conseiller = new(AuthentificationTest.EmployeId, "conseiller.02");
    private const string MotifValide = "Épargne pour un projet immobilier, demandée en agence.";

    private static async Task<FicheClient> FicheAsync() =>
        (await new FakeClientsApi(Options.Create(new DemoOptions()), TimeProvider.System).LireFicheAsync(Conseiller, Houenou, CancellationToken.None))!;

    private static SaisieOuverture Saisie(string? type = "epargne", string? intitule = "Épargne projet", string? origine = "especes",
        string? depot = "50 000", string? justificatif = null, string? motif = MotifValide) =>
        new(type, intitule, origine, depot, justificatif, motif);

    [Theory]
    [InlineData("50 000", 50_000)]
    [InlineData("50000", 50_000)]
    [InlineData("50000 F", 50_000)]
    [InlineData("50\u00A0000\u00A0F", 50_000)]
    [InlineData(" 10000 ", 10_000)]
    public void Montant_lu(string saisie, int attendu) => Assert.Equal(attendu, VueOuvertureCompte.LireMontant(saisie));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12,5")]
    [InlineData("-5000")]
    [InlineData("1e6")]
    [InlineData("dix mille")]
    [InlineData("1234567890123")]
    public void Montant_illisible(string? saisie) => Assert.Null(VueOuvertureCompte.LireMontant(saisie));

    [Theory]
    [InlineData("courant", TypeCompte.Courant)]
    [InlineData("epargne", TypeCompte.Epargne)]
    [InlineData("pro", TypeCompte.Professionnel)]
    [InlineData("Epargne", null)]
    [InlineData("2", null)]
    [InlineData(null, null)]
    public void Type_lu_strictement(string? code, TypeCompte? attendu) => Assert.Equal(attendu, VueOuvertureCompte.LireType(code));

    [Fact]
    public async Task Un_compte_professionnel_est_refuse_a_un_client_particulier_avant_l_api()
    {
        var v = VueOuvertureCompte.Valider(Saisie(type: "pro", justificatif: "RB/COT/23 B 12345"), await FicheAsync(), Guid.NewGuid());

        Assert.Null(v.Demande);
        Assert.Equal("Un compte professionnel est réservé à un client professionnel.", v.Erreurs[nameof(SaisieOuverture.Type)]);
    }

    [Fact]
    public async Task Demande_valide()
    {
        var cle = Guid.NewGuid();
        var v = VueOuvertureCompte.Valider(Saisie(intitule: "   ", motif: "  " + MotifValide + "  "), await FicheAsync(), cle);
        Assert.Empty(v.Erreurs);
        var d = v.Demande!;
        Assert.Equal((cle, Houenou, TypeCompte.Epargne, "Épargne", "XOF", 50_000m, OrigineDepot.Especes),
            (d.Cle, d.ClientId, d.Type, d.Intitule, d.Devise, d.DepotInitial, d.Origine));
        Assert.Null(d.CompteSource);
        Assert.Equal(MotifValide, d.Motif);

        var virement = VueOuvertureCompte.Valider(Saisie(origine: "virement"), await FicheAsync(), cle).Demande!;
        Assert.Equal((OrigineDepot.Virement, "CPT-0091"), (virement.Origine, virement.CompteSource));
    }

    [Theory]
    [InlineData("geler", "Type")]
    [InlineData(null, "Type")]
    public async Task Type_obligatoire(string? type, string champ) =>
        Assert.True(VueOuvertureCompte.Valider(Saisie(type: type), await FicheAsync(), Guid.NewGuid()).Erreurs.ContainsKey(champ));

    [Fact]
    public async Task Erreurs_par_champ()
    {
        var fiche = await FicheAsync();
        string? Erreur(SaisieOuverture s, string champ) => VueOuvertureCompte.Valider(s, fiche, Guid.NewGuid()).Erreurs.GetValueOrDefault(champ);

        Assert.Equal("Le dépôt initial doit être d'au moins " + Format.Francs(10_000) + ".", Erreur(Saisie(depot: "5000"), "Depot"));
        Assert.Equal("Saisissez un montant en francs, sans décimales.", Erreur(Saisie(depot: "10 000,50"), "Depot"));
        Assert.StartsWith("Au-delà de", Erreur(Saisie(depot: "200000000"), "Depot"));
        Assert.Equal("Solde insuffisant sur CPT-0091 : " + Format.Francs(1_254_300) + ".", Erreur(Saisie(origine: "virement", depot: "2000000"), "Depot"));
        Assert.Equal("Choisissez l'origine du dépôt.", Erreur(Saisie(origine: "cheque"), "Origine"));
        Assert.Equal("Un compte professionnel exige la référence du justificatif (RCCM).", Erreur(Saisie(type: "pro"), "Justificatif"));
        Assert.Null(Erreur(Saisie(type: "pro", justificatif: "RB/COT/2026/B/1234"), "Justificatif"));
        Assert.NotNull(Erreur(Saisie(justificatif: new string('x', 41)), "Justificatif"));
        Assert.NotNull(Erreur(Saisie(intitule: new string('x', 61)), "Intitule"));
        Assert.Equal("Le motif doit faire entre 20 et 500 caractères.", Erreur(Saisie(motif: "trop court"), "Motif"));
        Assert.NotNull(Erreur(Saisie(motif: new string('m', 501)), "Motif"));
        Assert.NotNull(Erreur(Saisie(motif: null), "Motif"));
    }

    [Fact]
    public async Task Ecran_mis_en_forme()
    {
        var vue = VueOuvertureCompte.Depuis(await FicheAsync(), new SaisieOuverture(null, null, null, null, null, null));
        Assert.Equal("A. Houénou", vue.NomCourt);
        Assert.Equal("CLI-000231 · Particulier · identité vérifiée", vue.Ligne);
        Assert.Equal("epargne", vue.TypeChoisi.Code);
        Assert.Equal("Épargne", vue.Intitule);
        Assert.Equal(["DÉJÀ DÉTENU · CPT-0091", null, "RCCM DEMANDÉ"], vue.Types.Select(t => t.Tag));
        Assert.Equal(["Espèces au guichet", "Virement depuis CPT-0091"], vue.Origines.Select(o => o.Libelle));
        Assert.Equal(("—", "Compte épargne", "Espèces"), (vue.RecapMontant, vue.RecapType, vue.RecapOrigine));

        var saisie = VueOuvertureCompte.Depuis(await FicheAsync(), Saisie(type: "courant", origine: "virement", depot: "75000"));
        Assert.Equal((Format.Francs(75_000), "Compte courant", "Virement CPT-0091"), (saisie.RecapMontant, saisie.RecapType, saisie.RecapOrigine));
    }

    [Fact]
    public void Etapes()
    {
        var e = VueOuvertureCompte.Etapes(EtapeOuverture.Verification);
        Assert.Equal(["Client", "Type et détails", "Vérification", "Confirmation"], e.Select(x => x.Libelle));
        Assert.Equal([true, true, false, false], e.Select(x => x.Faite));
        Assert.Equal([false, false, true, false], e.Select(x => x.Courante));
    }
}

/// <summary>Ouverture factice : effet sur la fiche, idempotence, refus.</summary>
public class FakeOuvertureCompteTests
{
    private static readonly Guid Houenou = FakeClientsApi.IdDe(231);
    private static readonly Acteur Conseiller = new(AuthentificationTest.EmployeId, "conseiller.02");

    private static DemandeOuverture Demande(Guid cle, TypeCompte type = TypeCompte.Epargne, decimal depot = 50_000m,
        OrigineDepot origine = OrigineDepot.Especes, string? source = null, string? justificatif = null, Guid? client = null) =>
        new(cle, client ?? Houenou, type, "Épargne projet", "XOF", depot, origine, source, justificatif, "Épargne pour un projet immobilier.");

    [Fact]
    public async Task Le_compte_apparait_sur_la_fiche_une_seule_fois()
    {
        var api = new FakeClientsApi(Options.Create(new DemoOptions()), TimeProvider.System);
        var cle = Guid.NewGuid();
        var r = await api.OuvrirCompteAsync(Conseiller, Demande(cle), CancellationToken.None);
        Assert.Equal(IssueOuverture.Ouvert, r.Issue);
        Assert.Matches("^CPT-[0-9]{4}$", r.Numero!);

        var encore = await api.OuvrirCompteAsync(Conseiller, Demande(cle), CancellationToken.None); // double envoi
        Assert.Equal(r.Numero, encore.Numero);

        var fiche = (await api.LireFicheAsync(Conseiller, Houenou, CancellationToken.None))!;
        Assert.Equal(3, fiche.Comptes.Count);
        Assert.Equal(3, fiche.Client.NombreComptes);
        var nouveau = Assert.Single(fiche.Comptes, c => c.Numero == r.Numero);
        Assert.Equal((TypeCompte.Epargne, 0m), (nouveau.Type, nouveau.Solde));
        Assert.Contains(fiche.Journal, j => j.Action == $"Ouverture du compte épargne {r.Numero}" && j.Auteur == "conseiller.02");

        var autre = await api.OuvrirCompteAsync(Conseiller, Demande(Guid.NewGuid()), CancellationToken.None);
        Assert.NotEqual(r.Numero, autre.Numero);
    }

    [Fact]
    public async Task Refus_de_l_api()
    {
        var api = new FakeClientsApi(Options.Create(new DemoOptions()), TimeProvider.System);
        Assert.Equal(IssueOuverture.Introuvable, (await api.OuvrirCompteAsync(Conseiller, Demande(Guid.NewGuid(), client: Guid.NewGuid()), CancellationToken.None)).Issue);

        var pro = await api.OuvrirCompteAsync(Conseiller, Demande(Guid.NewGuid(), TypeCompte.Professionnel), CancellationToken.None);
        Assert.Equal(IssueOuverture.Refuse, pro.Issue);
        Assert.Contains("RCCM", pro.Refus);

        var petit = await api.OuvrirCompteAsync(Conseiller, Demande(Guid.NewGuid(), depot: 5_000m), CancellationToken.None);
        Assert.Equal(IssueOuverture.Refuse, petit.Issue);

        var solde = await api.OuvrirCompteAsync(Conseiller, Demande(Guid.NewGuid(), depot: 2_000_000m, origine: OrigineDepot.Virement, source: "CPT-0091"), CancellationToken.None);
        Assert.Equal(IssueOuverture.Refuse, solde.Issue);
        Assert.StartsWith("Solde insuffisant sur CPT-0091", solde.Refus);

        var epargne = await api.OuvrirCompteAsync(Conseiller, Demande(Guid.NewGuid(), origine: OrigineDepot.Virement, source: "CPT-0112"), CancellationToken.None);
        Assert.Equal(IssueOuverture.Refuse, epargne.Issue);

        Assert.Equal(2, (await api.LireFicheAsync(Conseiller, Houenou, CancellationToken.None))!.Comptes.Count); // rien n'a été ouvert
    }
}

public class OuvertureCompteIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private static readonly string Houenou = FakeClientsApi.IdDe(231).ToString();
    private const string Url = "/Conseil/Clients/OuvrirCompte";
    private static string Pour(string id) => $"{Url}?client={id}";
    private const string MotifValide = "Épargne pour un projet immobilier, demandée en agence.";

    private static string Texte(string html) => WebUtility.HtmlDecode(html);

    private static (string, string)[] Champs(string type = "epargne", string depot = "50 000", string origine = "especes", string motif = MotifValide) =>
        [("Type", type), ("Intitule", "Épargne projet"), ("Origine", origine), ("Depot", depot), ("Justificatif", ""), ("Motif", motif)];

    private async Task<string> PageAsync(string url)
    {
        var reponse = await usine.Client(RolesApi.Conseiller).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        return Texte(await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sans_client_on_choisit_d_abord_le_client()
    {
        var html = await PageAsync(Url);
        Assert.Contains("<title>Ouvrir un compte · StarBank</title>", html);
        Assert.Contains("Pour quel client ?", html);
        Assert.Contains($"href=\"{Pour(Houenou)}\"", html);
        Assert.Contains("CLI-000231 · Particulier · 2 comptes", html);
        Assert.Matches("class=\"etape\" aria-current=\"step\">\\s*<span class=\"etape-n\">1</span>Client", html);

        var recherche = await PageAsync(Url + "?q=bello");
        Assert.Contains("Rachidatou Bello", recherche);
        Assert.DoesNotContain("Akpédjé Houénou", recherche);
        Assert.Contains("Aucun client ne correspond", await PageAsync(Url + "?q=zzzz"));
    }

    [Fact]
    public async Task Formulaire_pour_le_client()
    {
        var html = await PageAsync(Pour(Houenou));
        foreach (var t in new[]
        {
            "CLI-000231", "NOUVEAU COMPTE", "Akpédjé Houénou", "CLI-000231 · Particulier · identité vérifiée", "Changer de client",
            "Type de compte", "DÉJÀ DÉTENU · CPT-0091", "RCCM DEMANDÉ", "Intitulé du compte", "Espèces au guichet",
            "Virement depuis CPT-0091", "Dépôt initial", "Référence du justificatif", "Motif de l'ouverture",
            "RÉCAPITULATIF", "A. Houénou", "Après validation", "Continuer vers la vérification",
        })
            Assert.Contains(t, html);
        Assert.Contains("name=\"Type\" value=\"epargne\" checked=\"checked\"", html);
        Assert.Contains("name=\"Origine\" value=\"especes\" checked=\"checked\"", html);
        Assert.Contains("value=\"Épargne\"", html); // intitulé par défaut
        Assert.Contains($"action=\"{Url}?client={Houenou}&handler=Verifier\"", html);
        Assert.Matches(@"<script src=""/js/ouverture\.[a-z0-9]+\.js"" defer>", html);
        Assert.Contains("data-sb-rapides hidden", html); // montants rapides : seulement avec le script
        Assert.Contains($"href=\"/Conseil/Clients/{Houenou}\" class=\"bo tr\">Annuler", html);
        Assert.DoesNotContain("role=\"dialog\"", html);
        Assert.DoesNotContain(" style=\"", html);

        // La fiche mène ici avec le client déjà choisi.
        Assert.Contains($"href=\"{Pour(Houenou)}\"", await PageAsync("/Conseil/Clients/" + Houenou));
    }

    [Theory]
    [InlineData("?client=3b0d6c1e-0000-4000-8000-000000099999", HttpStatusCode.NotFound)]
    [InlineData("?client=pas-un-guid", HttpStatusCode.OK)] // ignoré : retour au choix du client
    public async Task Client_inconnu(string requete, HttpStatusCode attendu)
    {
        var reponse = await usine.Client(RolesApi.Conseiller).GetAsync(Url + requete);
        Assert.Equal(attendu, reponse.StatusCode);
    }

    [Fact]
    public async Task Un_visiteur_anonyme_est_renvoye_vers_la_connexion()
    {
        var reponse = await usine.Client().GetAsync(Pour(Houenou));
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.StartsWith("/Connexion", reponse.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData(RolesApi.Comptable)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.RH)]
    public async Task Les_autres_metiers_n_y_ont_pas_acces(string role)
    {
        var reponse = await usine.Client(role).GetAsync(Pour(Houenou));
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/AccesRefuse", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Saisie_invalide_les_erreurs_sous_les_champs()
    {
        var client = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(client, Pour(Houenou));
        var reponse = await client.PostAsync(Pour(Houenou) + "&handler=Verifier",
            Formulaires.Champs(jeton, Champs(type: "pro", depot: "5000", motif: "court")));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        var html = Texte(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("Le dépôt initial doit être d'au moins " + Format.Francs(10_000) + ".", html);
        Assert.Contains("Un compte professionnel exige la référence du justificatif (RCCM).", html);
        Assert.Contains("champ-aide champ-aide--err", html); // motif
        Assert.Contains("name=\"Type\" value=\"pro\" checked=\"checked\"", html); // la saisie est conservée
        Assert.Contains("value=\"5000\"", html);
        Assert.DoesNotContain("role=\"dialog\"", html);
    }

    [Fact]
    public async Task Verification_puis_ouverture_et_double_envoi()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(client, Pour(Houenou));

        // Étape 3 : la fenêtre de vérification reprend la demande et porte la clé d'idempotence.
        var verif = Texte(await (await client.PostAsync(Pour(Houenou) + "&handler=Verifier", Formulaires.Champs(jeton, Champs()))).Content.ReadAsStringAsync());
        Assert.Contains("role=\"dialog\" aria-modal=\"true\"", verif);
        Assert.Contains("Confirmer l'ouverture ?", verif);
        Assert.Contains("Compte épargne · " + Format.Francs(50_000), verif);
        Assert.Contains($"« {MotifValide} »", verif);
        Assert.Contains($"formaction=\"{Url}?client={Houenou}&handler=Modifier\"", verif);
        var cle = Regex.Match(verif, "name=\"Cle\" value=\"([0-9a-f-]{36})\"").Groups[1].Value;
        Assert.NotEmpty(cle);

        // Étape 4 : ouverture, redirection, fenêtre « Compte créé ».
        var champs = Champs().Append(("Cle", cle)).ToArray();
        var ouverture = await client.PostAsync(Pour(Houenou) + "&handler=Confirmer", Formulaires.Champs(jeton, champs));
        Assert.Equal(HttpStatusCode.Redirect, ouverture.StatusCode);
        Assert.Equal(Pour(Houenou), ouverture.Headers.Location!.OriginalString);

        var ok = Texte(await client.GetStringAsync(Pour(Houenou)));
        Assert.Contains("Compte épargne créé", ok);
        Assert.Matches("CPT-[0-9]{4}</span> · dépôt initial de " + Regex.Escape(Format.Francs(50_000)) + " à confirmer au guichet", ok);
        Assert.Matches("class=\"etape\" aria-current=\"step\">\\s*<span class=\"etape-n\">4</span>Confirmation", ok);
        Assert.DoesNotContain("Compte épargne créé", Texte(await client.GetStringAsync(Pour(Houenou)))); // une seule fois

        // Le même formulaire renvoyé (double clic, retour arrière) n'ouvre pas un deuxième compte.
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync(Pour(Houenou) + "&handler=Confirmer", Formulaires.Champs(jeton, champs))).StatusCode);
        var fiche = Texte(await client.GetStringAsync("/Conseil/Clients/" + Houenou));
        Assert.Equal(3, Regex.Matches(fiche, "class=\"compte-nom\"").Count);
        Assert.Contains("ENCOURS TOTAL · 3 COMPTES", fiche);
        Assert.Matches("Ouverture du compte épargne CPT-[0-9]{4}", fiche);
    }

    [Fact]
    public async Task Revenir_garde_la_saisie()
    {
        var client = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(client, Pour(Houenou));
        var html = Texte(await (await client.PostAsync(Pour(Houenou) + "&handler=Modifier",
            Formulaires.Champs(jeton, Champs(type: "courant", depot: "75000")))).Content.ReadAsStringAsync());
        Assert.DoesNotContain("role=\"dialog\"", html);
        Assert.Contains("name=\"Type\" value=\"courant\" checked=\"checked\"", html);
        Assert.Contains("value=\"75000\"", html);
        Assert.Contains(Format.Francs(75_000), html); // récapitulatif
    }

    [Fact]
    public async Task Confirmation_sans_cle_ni_jeton_refusee()
    {
        var client = usine.Client(RolesApi.Conseiller);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Pour(Houenou) + "&handler=Confirmer",
            new FormUrlEncodedContent(Champs().Append(("Cle", Guid.NewGuid().ToString())).Select(c => new KeyValuePair<string, string>(c.Item1, c.Item2))))).StatusCode);

        var jeton = await Formulaires.JetonAsync(client, Pour(Houenou));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Pour(Houenou) + "&handler=Confirmer", Formulaires.Champs(jeton, Champs()))).StatusCode);
    }

    [Fact]
    public async Task Confirmation_revalidee_par_le_serveur()
    {
        await using var u = new UsineBackOffice();
        var client = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(client, Pour(Houenou));
        // Champs cachés modifiés après la vérification : la confirmation revalide tout avant d'appeler l'API.
        var html = Texte(await (await client.PostAsync(Pour(Houenou) + "&handler=Confirmer",
            Formulaires.Champs(jeton, [.. Champs(depot: "10000000", origine: "virement"), ("Cle", Guid.NewGuid().ToString())]))).Content.ReadAsStringAsync());
        Assert.Contains("Solde insuffisant sur CPT-0091", html); // validation du back-office, avant l'API
        Assert.DoesNotContain("role=\"dialog\"", html);
    }

    [Fact]
    public async Task Etat_erreur_avec_reference_d_incident()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var html = Texte(await (await u.Client(RolesApi.Conseiller).GetAsync(Pour(Houenou))).Content.ReadAsStringAsync());
        Assert.Contains("Impossible de préparer l'ouverture", html);
        Assert.Contains("L'API Core ne répond pas (503). Vos données ne sont pas perdues.", html);
        Assert.Matches(new Regex("<span class=\"bandeau-err-ref\">INC-[0-9A-F]{4}-[0-9]{2}</span>"), html);
        Assert.DoesNotContain("Continuer vers la vérification", html);
    }
}
