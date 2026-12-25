using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Avatars;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Pages;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ossature;

/// <summary>Images des employés et des clients : dessin par défaut, choix, photo.</summary>
public class AvatarsTests
{
    private const string Page = "/MesParametres";
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly string MonImage = AvatarTagHelper.Url(AuthentificationTest.EmployeId);

    private static async Task<HttpResponseMessage> EnvoyerAsync(HttpClient client, byte[] octets)
    {
        var jeton = await Formulaires.JetonAsync(client, Page);
        var fichier = new ByteArrayContent(octets);
        fichier.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return await client.PostAsync(Page + "?handler=Photo", new MultipartFormDataContent
        {
            { new StringContent(jeton), "__RequestVerificationToken" }, { fichier, "photo", "photo.jpg" }
        });
    }

    private static async Task<string> TexteAsync(HttpResponseMessage r) => WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

    [Fact]
    public void Le_dessin_par_defaut_ne_depend_ni_de_l_ordre_ni_des_accents()
    {
        Assert.Equal(Dessins.PourNom("Adjoa Hounkpè"), Dessins.PourNom("HOUNKPE  Adjoa"));
        // Fixe d'un démarrage à l'autre, et réparti : 2 000 personnes se servent des vingt dessins.
        Assert.Equal("chouette", Dessins.PourNom("Adjoa Hounkpè").Nom);
        var parts = Enumerable.Range(0, 2000).GroupBy(i => Dessins.PourNom("Client " + i)).Select(g => g.Count()).ToList();
        Assert.Equal(Dessins.Tous.Count, parts.Count);
        Assert.All(parts, n => Assert.InRange(n, 50, 170));
    }

    [Fact]
    public async Task Chaque_dessin_du_catalogue_a_son_fichier()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.RH);
        foreach (var d in Dessins.Tous.Append(Dessins.Employe).Append(Dessins.Administrateur))
            Assert.Equal("image/svg+xml", (await client.GetAsync(d.Url)).Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData(RolesApi.Guichetier, "Employé")]
    [InlineData(RolesApi.Administrateur, "Administrateur")]
    public async Task La_barre_montre_l_image_et_le_statut_sans_le_nom(string role, string statut)
    {
        await using var usine = new UsineBackOffice();
        var html = await TexteAsync(await usine.Client(role).GetAsync(Page));
        Assert.Matches($"src=\"{MonImage}[^\"]*\"[^>]*>\\s*<span class=\"sb-role\">{statut}</span>", html);
        Assert.DoesNotContain("S. Adjovi", html);
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Administrateur)]
    public async Task Choisir_un_dessin_puis_envoyer_sa_photo(string role)
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(role);

        var choix = await client.PostAsync(Page + "?handler=Dessin", Formulaires.Champs(await Formulaires.JetonAsync(client, Page), ("dessin", "calao")));
        Assert.Equal(HttpStatusCode.Redirect, choix.StatusCode);
        Assert.Equal("/img/avatars/calao.svg", (await client.GetAsync(MonImage)).Headers.Location?.OriginalString);
        Assert.Matches("value=\"calao\"[^>]*aria-pressed=\"true\"", await TexteAsync(await client.GetAsync(Page)));

        Assert.Equal(HttpStatusCode.Redirect, (await EnvoyerAsync(client, Jpeg)).StatusCode);
        var photo = await client.GetAsync(MonImage);
        Assert.Equal(("image/jpeg", "nosniff"), (photo.Content.Headers.ContentType?.MediaType, photo.Headers.GetValues("X-Content-Type-Options").Single()));
        Assert.Equal(Jpeg, await photo.Content.ReadAsByteArrayAsync());

        var revisite = new HttpRequestMessage(HttpMethod.Get, MonImage);
        revisite.Headers.IfNoneMatch.Add(photo.Headers.ETag!);
        Assert.Equal(HttpStatusCode.NotModified, (await client.SendAsync(revisite)).StatusCode);
        Assert.DoesNotContain("aria-pressed=\"true\"", await TexteAsync(await client.GetAsync(Page)));
    }

    [Theory]
    [InlineData(RolesApi.Guichetier, "employe", "administrateur")]
    [InlineData(RolesApi.Administrateur, "administrateur", "employe")]
    public async Task Sans_choix_l_image_est_celle_du_statut_et_on_peut_y_revenir(string role, string attendue, string interdite)
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(role);
        async Task<HttpResponseMessage> ChoisirAsync(string dessin) =>
            await client.PostAsync(Page + "?handler=Dessin", Formulaires.Champs(await Formulaires.JetonAsync(client, Page), ("dessin", dessin)));
        async Task<string?> ImageAsync()
        {
            var html = await TexteAsync(await client.GetAsync(Page));
            var url = System.Text.RegularExpressions.Regex.Match(html, $"src=\"({MonImage}[^\"]*)\"").Groups[1].Value;
            return (await client.GetAsync(url)).Headers.Location?.OriginalString;
        }

        Assert.Equal($"/img/avatars/{attendue}.svg", await ImageAsync());
        await ChoisirAsync("lion");
        Assert.Equal("/img/avatars/lion.svg", await ImageAsync());
        Assert.Contains("n'existe pas", await TexteAsync(await ChoisirAsync(interdite))); // l'image de l'autre statut n'est pas proposée
        await ChoisirAsync(attendue);
        Assert.Equal($"/img/avatars/{attendue}.svg", await ImageAsync());
    }

    [Theory]
    [InlineData("::1", "#1")]
    [InlineData("127.0.0.1", "#1")]
    [InlineData("10.10.30.22", "10.10.30.22")]
    [InlineData("poste-conseiller-01", "poste-conseiller-01")]
    public void Le_menu_montre_un_nom_court_pour_la_machine_elle_meme(string poste, string affiche) =>
        Assert.Equal(affiche, StarBank.BackOffice.Securite.ReseauInterne.NomCourt(poste));

    [Fact]
    public async Task Une_image_refusee_dit_pourquoi_et_garde_l_ancienne()
    {
        await using var usine = new UsineBackOffice();
        var client = usine.Client(RolesApi.RH);

        Assert.Contains("n'est pas une photo", await TexteAsync(await EnvoyerAsync(client, "<svg/>"u8.ToArray())));
        Assert.Contains("dépasse 600 Ko", await TexteAsync(await EnvoyerAsync(client, new byte[MesParametresModel.OctetsMax + 1])));
        Assert.Contains("Choisissez d'abord", await TexteAsync(await EnvoyerAsync(client, [])));
        var inconnu = await client.PostAsync(Page + "?handler=Dessin", Formulaires.Champs(await Formulaires.JetonAsync(client, Page), ("dessin", "../secret")));
        Assert.Contains("n'existe pas", await TexteAsync(inconnu));
        Assert.Equal(Dessins.Employe.Url, (await client.GetAsync(MonImage)).Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Sans_connexion_pas_d_image()
    {
        await using var usine = new UsineBackOffice();
        Assert.StartsWith("https://localhost/Connexion", (await usine.Client().GetAsync(MonImage)).Headers.Location?.ToString());
    }

    private sealed class ApiEnPanne : IAvatarsApi
    {
        public int Appels;
        private static ApiCoreException Panne() => new(null, "panne simulée");
        public Task<IReadOnlyList<ChoixAvatar>> ListerAsync(CancellationToken ct) { Interlocked.Increment(ref Appels); throw Panne(); }
        public Task<PhotoEmploye?> LirePhotoAsync(Guid employeId, CancellationToken ct) => throw Panne();
        public Task ChoisirDessinAsync(Guid moi, string dessin, CancellationToken ct) => throw Panne();
        public Task EnvoyerPhotoAsync(Guid moi, byte[] contenu, CancellationToken ct) => throw Panne();
    }

    [Fact]
    public async Task Une_panne_montre_les_dessins_par_defaut_sans_rappeler_l_API_a_chaque_image()
    {
        var api = new ApiEnPanne();
        await using var usine = new UsineBackOffice();
        usine.Remplacements.Add(s => { s.RemoveAll<IAvatarsApi>(); s.AddSingleton<IAvatarsApi>(api); });
        var client = usine.Client(RolesApi.RH);

        var images = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => client.GetAsync(AvatarTagHelper.Url(Guid.NewGuid()))));

        Assert.All(images, r => Assert.StartsWith("/img/avatars/", r.Headers.Location?.OriginalString));
        Assert.Equal(1, api.Appels);
        Assert.Contains("n'a pas abouti", await TexteAsync(await EnvoyerAsync(client, Jpeg)));
    }
}
