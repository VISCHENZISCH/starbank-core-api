using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ecran20Guichet;

public class GuichetTests
{
    private static string Url(string compte = "CPT-0091", string sens = "depot") => $"/Guichet/Operation?sens={sens}&compte={compte}";

    private static (string, string)[] Saisie(string montant, string compte = "CPT-0091", string piece = "BJ4521") =>
        [("Montant", montant), ("Piece", "cni"), ("NumeroPiece", piece), ("Motif", "Versement d'espèces au guichet de l'agence")];

    [Fact]
    public async Task Regles_et_liens()
    {
        Assert.Equal(1_000_000m, ReglesGuichet.SeuilValidation);
        Assert.Equal(SensGuichet.Retrait, LiensGuichet.LireSens("retrait"));
        Assert.Null(LiensGuichet.LireSens("autre"));
        Assert.Equal("/Guichet/Operation?sens=retrait&compte=CPT-0091", LiensGuichet.NouvelleOperation(SensGuichet.Retrait, "CPT-0091"));
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("/Guichet/Caisse")]
    [InlineData("/Guichet/Comptes")]
    [InlineData("/Guichet/Journal")]
    [InlineData("/Guichet/Operation?sens=depot")]
    public async Task Pages_affichees_sans_style_en_ligne(string url)
    {
        await using var usine = new UsineBackOffice();
        var reponse = await usine.Client(RolesApi.Guichetier).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.DoesNotContain(" style=\"", await reponse.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Comptable)]
    public async Task Autres_roles_sans_acces(string role)
    {
        await using var usine = new UsineBackOffice();
        var reponse = await usine.Client(role).GetAsync("/Guichet/Caisse");
        Assert.Equal(HttpStatusCode.Redirect, reponse.StatusCode);
        Assert.Equal("/AccesRefuse", reponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Panne_de_l_api_affiche_un_bandeau()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var reponse = await usine.Client(RolesApi.Guichetier).GetAsync("/Guichet/Caisse");
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains("Référence", await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sens_inconnu_donne_400_et_compte_inconnu_404()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/Guichet/Operation?sens=autre")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url("CPT-9999"))).StatusCode);
    }

    [Fact]
    public async Task Post_sans_jeton_antiforgery_refuse()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var reponse = await client.PostAsync(Url() + "&handler=Verifier", new FormUrlEncodedContent(new Dictionary<string, string> { ["Montant"] = "5000" }));
        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Montant_invalide_est_refuse_sans_fenetre_de_verification()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, Url());
        var reponse = await client.PostAsync(Url() + "&handler=Verifier", Formulaires.Champs(jeton, Saisie("10")));
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.DoesNotContain("name=\"Cle\"", await reponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Depot_valide_ouvre_la_verification_puis_confirmation_redirige()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.Guichetier);
        var jeton = await Formulaires.JetonAsync(client, Url());
        var verif = await client.PostAsync(Url() + "&handler=Verifier", Formulaires.Champs(jeton, Saisie("150000")));
        var html = await verif.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, verif.StatusCode);
        var m = System.Text.RegularExpressions.Regex.Match(html, "name=\"Cle\" value=\"([0-9a-f-]+)\"");
        Assert.True(m.Success);

        var champs = Saisie("150000").Append(("Cle", m.Groups[1].Value));
        // Sans la case de confirmation : la fenêtre reste ouverte.
        var sans = await client.PostAsync(Url() + "&handler=Confirmer", Formulaires.Champs(jeton, champs.ToArray()));
        Assert.Equal(HttpStatusCode.OK, sans.StatusCode);

        var avec = await client.PostAsync(Url() + "&handler=Confirmer", Formulaires.Champs(jeton, champs.Append(("Confirme", "true")).ToArray()));
        Assert.Equal(HttpStatusCode.Redirect, avec.StatusCode);
    }

    [Fact]
    public async Task Au_dela_du_seuil_l_operation_part_en_attente()
    {
        await using var usine = new UsineBackOffice();
        var api = new FakeGuichetApi(Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions()), TimeProvider.System);
        var g = new Guichetier(AuthentificationTest.EmployeId, "guichet.01");
        var r = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0091", SensGuichet.Depot, 1_500_000m, "Dépôt exceptionnel de la société", new(TypePiece.CarteIdentite, "BJ4521")), CancellationToken.None);
        Assert.Equal(IssueOperation.EnAttente, r.Issue);
        var e = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0091", SensGuichet.Depot, 1_000_000m, null, new(TypePiece.CarteIdentite, "BJ4521")), CancellationToken.None);
        Assert.Equal(IssueOperation.Executee, e.Issue);
    }

    [Fact]
    public async Task Les_retraits_en_attente_reduisent_le_solde_disponible()
    {
        var api = new FakeGuichetApi(Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions()), TimeProvider.System);
        var g = new Guichetier(AuthentificationTest.EmployeId, "guichet.01");
        const string motif = "Achat d'un véhicule, facture pro forma présentée par le client.";
        // CPT-0127 : 4 300 000 F. Deux retraits de 2 500 000 F en attente dépasseraient le solde.
        var a = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0127", SensGuichet.Retrait, 2_500_000m, motif, new(TypePiece.Passeport, "PA6129")), CancellationToken.None);
        Assert.Equal(IssueOperation.EnAttente, a.Issue);
        var b = await api.EnregistrerAsync(g, new DemandeOperation(Guid.NewGuid(), "CPT-0127", SensGuichet.Retrait, 2_500_000m, motif, new(TypePiece.Passeport, "PA6129")), CancellationToken.None);
        Assert.Equal(IssueOperation.Refusee, b.Issue);
        Assert.Contains("disponible", b.Refus);
    }

    [Fact]
    public async Task Meme_cle_ne_cree_pas_deux_operations()
    {
        var api = new FakeGuichetApi(Microsoft.Extensions.Options.Options.Create(new StarBank.BackOffice.Commun.ApiCore.Auth.DemoOptions()), TimeProvider.System);
        var g = new Guichetier(AuthentificationTest.EmployeId, "guichet.01");
        var d = new DemandeOperation(Guid.NewGuid(), "CPT-0102", SensGuichet.Depot, 5_000m, null, new(TypePiece.CarteIdentite, "BJ1188"));
        var a = await api.EnregistrerAsync(g, d, CancellationToken.None);
        var b = await api.EnregistrerAsync(g, d, CancellationToken.None);
        Assert.Equal(a.Reference, b.Reference);
    }
}
