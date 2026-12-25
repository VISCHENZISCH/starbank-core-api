using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.Auth;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Guichet.Operations;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Guichet;

/// <summary>Pièce présentée normalisée comme l'API, et clé d'idempotence gardée quand la réponse de l'API se perd.</summary>
public class GuichetRevueTests
{
    private static readonly CompteGuichet Compte = new("CPT-0200", "Koffi Zinsou", TypeCompteGuichet.Courant, 900_000m,
        StatutCompteGuichet.Actif, new PieceEnregistree(TypePiece.CarteSejour, "/789"));

    [Theory]
    [InlineData("CS-2024/789", "CS2024/789")]         // tiret retiré, barre gardée (comme l'API et le Conseil)
    [InlineData("cs 2024 /789", "CS2024/789")]
    [InlineData("AB12345678901234567890123/789", "AB12345678901234567890123/789")] // 29 caractères : au-delà de l'ancienne borne de 20
    public void La_piece_presentee_est_normalisee_comme_dans_l_api(string saisie, string attendu)
    {
        var v = VueOperation.Valider(new SaisieOperation("50000", "sejour", saisie, null), SensGuichet.Retrait, Compte, Guid.NewGuid());

        Assert.Empty(v.Erreurs);
        Assert.Equal(attendu, v.Demande!.Piece!.Numero);
    }

    [Fact]
    public void Les_bornes_du_numero_de_piece_sont_celles_de_l_api()
    {
        Assert.Equal((5, 30), (ReglesGuichet.NumeroPieceMin, ReglesGuichet.NumeroPieceMax));
        var v = VueOperation.Valider(new SaisieOperation("50000", "sejour", "A1B2C3D4E5F6G7H8I9J0K1L2M3N4O5/789", null),
            SensGuichet.Retrait, Compte, Guid.NewGuid());
        Assert.True(v.Erreurs.ContainsKey(nameof(SaisieOperation.NumeroPiece)));
    }

    /// <summary>L'API enregistre l'opération mais la réponse n'arrive pas (délai dépassé).</summary>
    private sealed class ReponsePerdue(IGuichetApi interne) : IGuichetApi
    {
        public Task<CaisseDuJour> LireCaisseAsync(Guichetier g, CancellationToken ct) => interne.LireCaisseAsync(g, ct);
        public Task<ResultatCaisse> OuvrirCaisseAsync(Guichetier g, decimal f, CancellationToken ct) => interne.OuvrirCaisseAsync(g, f, ct);
        public Task<ResultatCaisse> CloturerCaisseAsync(Guichetier g, decimal e, CancellationToken ct) => interne.CloturerCaisseAsync(g, e, ct);
        public Task<CaisseDuJour> LireAncienneCaisseAsync(Guichetier g, DateOnly j, CancellationToken ct) => interne.LireAncienneCaisseAsync(g, j, ct);
        public Task<ResultatCaisse> CloturerAncienneCaisseAsync(Guichetier g, DateOnly j, decimal e, string m, CancellationToken ct) => interne.CloturerAncienneCaisseAsync(g, j, e, m, ct);
        public Task<IReadOnlyList<CompteGuichet>> RechercherComptesAsync(Guichetier g, string? t, CancellationToken ct) => interne.RechercherComptesAsync(g, t, ct);
        public Task<CompteGuichet?> LireCompteAsync(Guichetier g, string n, CancellationToken ct) => interne.LireCompteAsync(g, n, ct);
        public Task<ResultatOperation> EnregistrerAsync(Guichetier g, DemandeOperation d, CancellationToken ct) =>
            throw new ApiCoreException(null, "L'API Core n'a pas répondu à temps.");
    }

    [Fact]
    public async Task Une_caisse_oubliee_se_cloture_a_l_ecran_avant_d_ouvrir_celle_du_jour()
    {
        await using var usine = new UsineBackOffice();
        usine.Configuration["ApiCore:Demo:EtatClients"] = "ancienne";
        var client = usine.Client(RolesApi.Guichetier);
        const string url = "/Guichet/Caisse";
        async Task<string> LireAsync(HttpResponseMessage r) => System.Net.WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        var html = await LireAsync(await client.GetAsync(url));
        Assert.Contains("Clôturer la caisse du ", html);
        Assert.DoesNotContain("id=\"t-ouvrir\"", html);
        var jour = System.Text.RegularExpressions.Regex.Match(html, "name=\"JourAncienne\" value=\"([0-9-]+)\"").Groups[1].Value;

        async Task<HttpResponseMessage> CloturerAsync(string motif) => await client.PostAsync(url + "?handler=CloturerAncienne", Formulaires.Champs(
            await Formulaires.JetonAsync(client, url), ("JourAncienne", jour), ("EspecesAncienne", "2 000 000"), ("MotifAncienne", motif)));

        Assert.Contains("id=\"MotifAncienne-aide\">Pourquoi la caisse n'a pas été clôturée le jour même, en 20 à 500 caractères", (await LireAsync(await CloturerAsync("oubli"))).Replace("champ-aide--err\" ", ""));
        Assert.Equal(System.Net.HttpStatusCode.Redirect, (await CloturerAsync("Oubli hier soir, espèces recomptées ce matin.")).StatusCode);
        html = await LireAsync(await client.GetAsync(url));
        Assert.Contains("id=\"t-ouvrir\"", html);
        Assert.DoesNotContain("id=\"t-ancienne\"", html);
    }

    [Fact]
    public async Task Apres_une_panne_a_la_confirmation_la_fenetre_reste_ouverte_avec_la_meme_cle()
    {
        await using var usine = new UsineBackOffice();
        usine.Remplacements.Add(s =>
        {
            s.RemoveAll<IGuichetApi>();
            s.AddSingleton<IGuichetApi>(sp => new ReponsePerdue(new FakeGuichetApi(sp.GetRequiredService<IOptions<DemoOptions>>(), TimeProvider.System)));
        });
        var client = usine.Client(RolesApi.Guichetier);
        const string url = "/Guichet/Operation?sens=depot&compte=CPT-0091";
        (string, string)[] saisie = [("Montant", "150000"), ("Motif", "Versement d'espèces au guichet de l'agence")];
        var jeton = await Formulaires.JetonAsync(client, url);
        var verif = await client.PostAsync(url + "&handler=Verifier", Formulaires.Champs(jeton, saisie));
        var cle = Regex.Match(await verif.Content.ReadAsStringAsync(), "name=\"Cle\" value=\"([0-9a-f-]+)\"").Groups[1].Value;
        Assert.NotEmpty(cle);

        var reponse = await client.PostAsync(url + "&handler=Confirmer",
            Formulaires.Champs(jeton, [.. saisie, ("Cle", cle), ("Confirme", "true")]));

        var html = await reponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, reponse.StatusCode);
        Assert.Contains($"name=\"Cle\" value=\"{cle}\"", html);
        Assert.Contains("ne refaites pas une opération déjà confirmée", WebUtility.HtmlDecode(html));
    }
}
