using System.Net;
using System.Text.RegularExpressions;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Ouvertures;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Conseil;

/// <summary>Demandes d'ouverture faites sur le site : liste, refus, création du client depuis la demande.</summary>
public class OuverturesTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private const string Url = "/Conseil/Ouvertures";
    private const string UrlNouveau = "/Conseil/Clients/Nouveau";
    private const string Motif = "Personne déjà cliente, accès en ligne proposé.";
    private static readonly Guid Prisca = FakeOuverturesApi.IdDe(1);

    private static async Task<string> HtmlAsync(HttpClient c, string url) =>
        WebUtility.HtmlDecode(await (await c.GetAsync(url)).Content.ReadAsStringAsync());

    private static (string, string)[] Saisie(params (string, string)[] en_plus) =>
    [
        ("Prenom", "Prisca"), ("Nom", "Ahouansou"), ("DateNaissance", "1996-03-21"), ("Piece", "cni"), ("NumeroPiece", "P9988776"),
        ("Telephone", "+229 01 66 01 22 04"), ("Adresse", "Porto-Novo"), ("Compte", "courant"), ("PieceVerifiee", "true"),
        ("Civilite", "Madame"), ("demande", Prisca.ToString()), ..en_plus,
    ];

    [Fact]
    public async Task La_liste_montre_les_demandes_et_leurs_deux_actions()
    {
        var c = usine.Client(RolesApi.Conseiller);
        var html = await HtmlAsync(c, Url);
        Assert.Contains("Madame Prisca Ahouansou", html);
        Assert.Contains("DEM-7KQ2MXRA", html);
        Assert.Contains($"{UrlNouveau}?demande={Prisca}", html);
        Assert.Contains($"{Url}?refuser={Prisca}", html);
        Assert.Contains("3 demandes d'ouverture à traiter", await HtmlAsync(c, "/Notifications"));
        Assert.DoesNotContain(" style=\"", html);
    }

    [Theory]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.Comptable)]
    [InlineData(RolesApi.RH)]
    public async Task Acces_refuse_aux_autres_roles(string role) =>
        Assert.Equal(HttpStatusCode.Redirect, (await usine.Client(role).GetAsync(Url)).StatusCode);

    [Fact]
    public async Task Refus_sans_jeton_antiforgery_rejete() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await usine.Client(RolesApi.Conseiller)
            .PostAsync($"{Url}?handler=Refuser", new FormUrlEncodedContent(new Dictionary<string, string>()))).StatusCode);

    [Fact]
    public async Task Refus_demande_un_motif_et_une_confirmation_puis_retire_la_demande()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, $"{Url}?refuser={Prisca}");

        var incomplet = await c.PostAsync($"{Url}?handler=Refuser", Formulaires.Champs(jeton, ("refuser", Prisca.ToString()), ("Motif", "court")));
        var html = await incomplet.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, incomplet.StatusCode);
        Assert.Contains("fenetre-refus", html);
        Assert.Contains("Cochez la case pour confirmer.", html);

        (string, string)[] complet = [("refuser", Prisca.ToString()), ("Motif", Motif), ("Confirme", "true")];
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync($"{Url}?handler=Refuser", Formulaires.Champs(jeton, complet))).StatusCode);
        var apres = await HtmlAsync(c, Url);
        Assert.Contains("Demande refusée", apres);
        Assert.DoesNotContain("Prisca", apres);

        // Rejouée, elle ne fait rien de plus.
        Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync($"{Url}?handler=Refuser", Formulaires.Champs(jeton, complet))).StatusCode);
        Assert.Contains("déjà été traitée", await HtmlAsync(c, Url));
    }

    [Fact]
    public async Task Le_formulaire_nouveau_client_est_deja_rempli()
    {
        var html = await HtmlAsync(usine.Client(RolesApi.Conseiller), $"{UrlNouveau}?demande={Prisca}");
        foreach (var valeur in new[] { "Prisca", "Ahouansou", "1996-03-21", "prisca.ahouansou@mail.bj", "Porto-Novo", "+229 01 66 01 22 04", Prisca.ToString() })
            Assert.Contains($"value=\"{valeur}\"", html);
        Assert.Matches(new Regex("value=\"Madame\"[^>]*checked"), html);
        // Une demande du site est toujours celle d'un particulier.
        Assert.DoesNotContain("type=professionnel", html);
    }

    [Fact]
    public async Task Une_demande_inconnue_ramene_a_la_liste()
    {
        var r = await usine.Client(RolesApi.Conseiller).GetAsync($"{UrlNouveau}?demande={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(Url, r.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Sans_courriel_le_client_ne_recevrait_pas_son_code()
    {
        var c = usine.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, UrlNouveau);
        var r = await c.PostAsync($"{UrlNouveau}?handler=Verifier", Formulaires.Champs(jeton, Saisie(("Email", ""))));
        Assert.Contains("code d'activation.", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Creer_le_client_accepte_la_demande()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.Conseiller);
        var jeton = await Formulaires.JetonAsync(c, UrlNouveau);
        var saisie = Saisie(("Email", "prisca.ahouansou@mail.bj"));

        // La fenêtre de vérification porte la demande jusqu'à la création.
        var verification = WebUtility.HtmlDecode(await (await c.PostAsync($"{UrlNouveau}?handler=Verifier", Formulaires.Champs(jeton, saisie))).Content.ReadAsStringAsync());
        var fenetre = verification[verification.IndexOf("fenetre-verification", StringComparison.Ordinal)..];
        Assert.Contains($"name=\"demande\" value=\"{Prisca}\"", fenetre);
        Assert.Contains("name=\"Civilite\" value=\"Madame\"", fenetre);

        var r = await c.PostAsync($"{UrlNouveau}?handler=Confirmer", Formulaires.Champs(jeton, [..saisie, ("Cle", Guid.NewGuid().ToString())]));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("code d'activation partent par e-mail", await HtmlAsync(c, UrlNouveau));
        Assert.DoesNotContain("Prisca", await HtmlAsync(c, Url));
    }

    [Theory]
    [InlineData("2290197454512", "+229 01 97 45 45 12")]
    [InlineData("0197454512", "+229 01 97 45 45 12")]
    [InlineData("33612345678", "33612345678")]
    public void Telephone_du_site_presente_comme_dans_une_fiche(string recu, string attendu) =>
        Assert.Equal(attendu, VueOuvertures.Telephone(recu));
}
