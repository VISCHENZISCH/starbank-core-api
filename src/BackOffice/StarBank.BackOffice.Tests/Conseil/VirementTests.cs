using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Virements;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Conseil;

public class VirementTests
{
    private static async Task<string> TexteAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
    }

    private static async Task<(HttpClient Client, CompteResume Source, CompteResume Destination, string Jeton)> PreparerAsync(UsineBackOffice u)
    {
        var c = u.Client(RolesApi.Conseiller);
        var liste = await u.Services.GetRequiredService<IClientsApi>().ListerComptesAsync(Guid.NewGuid(), new RechercheComptes(null, StatutCompte.Actif, null, 1, 100), default);
        var source = liste.Comptes.First(x => x.Solde > 100_000m);
        return (c, source, liste.Comptes.First(x => x.ClientId != source.ClientId), await Formulaires.JetonAsync(c, VueVirement.Adresse(source.Numero)));
    }

    private static (string, string)[] Champs(string destination, string nom, string montant = "50 000") =>
        [("Destination", destination), ("Beneficiaire", nom), ("Montant", montant), ("Libelle", "Loyer de janvier")];

    [Fact]
    public async Task Choisir_un_compte_verifier_puis_confirmer()
    {
        await using var u = new UsineBackOffice();
        var (c, source, destination, jeton) = await PreparerAsync(u);
        Assert.Contains("Quel compte débiter", await TexteAsync(await c.GetAsync(VueVirement.Adresse())));
        Assert.Contains("Faire un virement", await TexteAsync(await c.GetAsync("/Conseil/Comptes/" + source.Numero)));

        var url = VueVirement.Adresse(source.Numero);
        var verif = await TexteAsync(await c.PostAsync(url + "&handler=Verifier", Formulaires.Champs(jeton, Champs(destination.Numero, destination.Titulaire))));
        Assert.Contains("fenetre-verification", verif);
        Assert.DoesNotContain(" style=\"", verif);
        var cle = Regex.Match(verif, "name=\"Cle\" value=\"([^\"]+)\"").Groups[1].Value;

        // Double clic sur « Confirmer » : la même référence, donc un seul virement.
        var references = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.Redirect, (await c.PostAsync(url + "&handler=Confirmer",
                Formulaires.Champs(jeton, [.. Champs(destination.Numero, destination.Titulaire, "50000"), ("Cle", cle)]))).StatusCode);
            var succes = await TexteAsync(await c.GetAsync(url));
            Assert.Contains("fenetre-succes", succes);
            references.Add(Regex.Match(succes, "TX-[0-9-]+").Value);
        }
        Assert.Equal(references[0], references[1]);
        Assert.DoesNotContain("fenetre-succes", await TexteAsync(await c.GetAsync(url)));
    }

    [Fact]
    public async Task Les_erreurs_de_saisie_et_le_refus_de_l_api_se_voient()
    {
        await using var u = new UsineBackOffice();
        var (c, source, destination, jeton) = await PreparerAsync(u);
        var url = VueVirement.Adresse(source.Numero);
        async Task<string> Verifier((string, string)[] champs) => await TexteAsync(await c.PostAsync(url + "&handler=Verifier", Formulaires.Champs(jeton, champs)));

        Assert.Contains("C'est le compte débité", await Verifier(Champs(source.Numero, "Awa")));
        Assert.Contains("Saisissez le nom du titulaire", await Verifier(Champs(destination.Numero, "")));
        Assert.Contains("Solde insuffisant", await Verifier(Champs(destination.Numero, "Awa", "999999999999")));
        Assert.Contains("sans décimales", await Verifier(Champs(destination.Numero, "Awa", "10,5")));

        var refus = await TexteAsync(await c.PostAsync(url + "&handler=Confirmer",
            Formulaires.Champs(jeton, [.. Champs(destination.Numero, "Quelqu'un d'autre"), ("Cle", Guid.NewGuid().ToString())])));
        Assert.Contains("Aucun compte ne correspond à ce numéro et à ce nom", refus);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync(url + "&handler=Confirmer", Formulaires.Champs(jeton, Champs(destination.Numero, "Awa")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(VueVirement.Adresse("CPT-9999"))).StatusCode);
    }

    [Theory]
    [InlineData(StatutCompte.Bloque, "est bloqué")]
    [InlineData(StatutCompte.Cloture, "est clôturé")]
    public void Un_compte_bloque_ou_cloture_ne_vire_rien(StatutCompte statut, string attendu)
    {
        var client = new ClientResume(Guid.NewGuid(), "Awa", "Houénou", TypeClient.Particulier, "CLI-1", 1, 5_000m, AccesEnLigne.SansAcces, null);
        var compte = new CompteResume(Guid.NewGuid(), "CPT-1", TypeCompte.Courant, 5_000m, statut, new DateOnly(2026, 1, 1), client.Id, "Awa Houénou", "CLI-1", null);
        Assert.Contains(attendu, VueVirement.Depuis(new DetailCompte(compte, client, [])).Empechement);
        Assert.Null(VueVirement.Depuis(new DetailCompte(compte with { Statut = StatutCompte.Actif }, client, [])).Empechement);
    }

    [Fact]
    public async Task Reserve_au_conseiller()
    {
        await using var u = new UsineBackOffice();
        Assert.Equal("/AccesRefuse", (await u.Client(RolesApi.Comptable).GetAsync(VueVirement.Adresse())).Headers.Location!.OriginalString);
    }
}
