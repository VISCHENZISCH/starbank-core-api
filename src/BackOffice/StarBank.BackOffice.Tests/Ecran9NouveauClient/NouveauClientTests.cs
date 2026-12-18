using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ecran9NouveauClient;

public class NouveauClientTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Url = "/Conseil/Clients/Nouveau";

    private static (string, string)[] Valide(string tel = "01 96 11 22 33", params (string, string)[] en_plus) =>
    [
        ("Prenom", "Fatou"), ("Nom", "Sagbo"), ("DateNaissance", "1990-05-12"), ("Piece", "cni"), ("NumeroPiece", "B7654321"),
        ("Telephone", tel), ("Email", ""), ("Adresse", "Cotonou, Akpakpa"), ("Compte", "courant"), ("PieceVerifiee", "true"), ..en_plus,
    ];

    [Fact]
    public async Task Page_affichee_au_conseiller_sans_style_en_ligne()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("Nouveau client", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Theory]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.Comptable)]
    [InlineData(RolesApi.RH)]
    public async Task Acces_refuse_aux_autres_roles(string role)
    {
        var r = await usine.Client(role).GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
    }

    [Fact]
    public async Task Sans_jeton_antiforgery_la_requete_est_refusee()
    {
        var r = await usine.Client(RolesApi.Conseiller).PostAsync(Url + "?handler=Verifier", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Saisie_invalide_affiche_les_erreurs()
    {
        var c = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync(Url + "?handler=Verifier", Formulaires.Champs(jeton, ("Telephone", "123")));
        var html = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Saisissez le prénom.", html);
        Assert.DoesNotContain("fenetre-verification", html);
    }

    [Fact]
    public async Task Verification_puis_creation_idempotente_puis_succes()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var v = await c.PostAsync(Url + "?handler=Verifier", Formulaires.Champs(jeton, Valide()));
        var html = await v.Content.ReadAsStringAsync();
        Assert.Contains("fenetre-verification", html);
        Assert.Contains("Créer le client", html);

        var cle = Guid.NewGuid().ToString();
        var champs = Valide("01 96 11 22 33", ("Cle", cle));
        var a = await c.PostAsync(Url + "?handler=Confirmer", Formulaires.Champs(jeton, champs));
        Assert.Equal(HttpStatusCode.Redirect, a.StatusCode);
        var suite = await (await c.GetAsync(Url)).Content.ReadAsStringAsync();
        Assert.Contains("fenetre-succes", suite);
        Assert.Contains("Fatou Sagbo", suite);

        // Même clé : pas de deuxième client, pas de doublon signalé.
        var b = await c.PostAsync(Url + "?handler=Confirmer", Formulaires.Champs(jeton, champs));
        Assert.Equal(HttpStatusCode.Redirect, b.StatusCode);
    }

    [Fact]
    public async Task Doublon_renvoie_un_lien_vers_la_fiche_existante()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync(Url + "?handler=Confirmer", Formulaires.Champs(jeton, Valide("01 97 45 45 12", ("Cle", Guid.NewGuid().ToString()))));
        var html = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("a déjà ce téléphone", html);
        Assert.Contains("href=\"/Conseil/Clients/", html);
    }

    [Fact]
    public async Task Confirmation_sans_cle_est_refusee()
    {
        var c = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, Url);
        var r = await c.PostAsync(Url + "?handler=Confirmer", Formulaires.Champs(jeton, Valide()));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }
}
