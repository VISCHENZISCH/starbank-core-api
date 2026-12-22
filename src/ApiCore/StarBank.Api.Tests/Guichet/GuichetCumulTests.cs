using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Guichet;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Guichet;

/// <summary>
/// Seuil de validation appliqué au cumul du jour, par compte et par sens : un gros retrait fractionné en opérations
/// sous le seuil attend tout de même un comptable.
/// </summary>
public class GuichetCumulTests
{
    private static async Task<string?> StatutAsync(HttpResponseMessage reponse)
    {
        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        return UsineApi.Valeur(await UsineApi.LireXmlAsync(reponse), "Statut");
    }

    private static Task<HttpResponseMessage> RetraitAsync(ContexteGuichet c, decimal montant, HttpClient? client = null) =>
        c.OperationAsync(Guid.NewGuid(), "Retrait", montant, piece: ContexteGuichet.NumeroPiece, client: client);

    [Fact]
    public async Task Un_retrait_fractionne_attend_un_comptable_des_que_le_cumul_du_jour_depasse_le_seuil()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();

        Assert.Equal("Executee", await StatutAsync(await RetraitAsync(c, 600_000m)));
        Assert.Equal("EnAttente", await StatutAsync(await RetraitAsync(c, 600_000m)));

        Assert.Equal(4_400_000m, await c.SoldeAsync());
        var enAttente = await c.Usine.BaseAsync(db => db.Transactions.AsNoTracking()
            .SingleAsync(t => t.Statut == StatutTransaction.EnAttente));
        Assert.Equal($"Retrait d'espèces · {GuichetService.LibelleCumul}", enAttente.Libelle);
        Assert.Null(enAttente.MotifSaisie);

        // Le comptable voit pourquoi l'opération l'attend.
        var liste = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"));
        var ligne = Assert.Single(liste.Elements());
        Assert.Equal(enAttente.Libelle, UsineApi.Valeur(ligne, "Libelle"));
        Assert.Null(UsineApi.Valeur(ligne, "MotifSaisie"));
    }

    [Fact]
    public async Task Un_cumul_egal_au_seuil_reste_execute()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();

        Assert.Equal("Executee", await StatutAsync(await RetraitAsync(c, 400_000m)));
        Assert.Equal("Executee", await StatutAsync(await RetraitAsync(c, 600_000m)));
    }

    [Fact]
    public async Task Le_cumul_compte_les_operations_de_tous_les_guichetiers()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();
        await c.Usine.AjouterEmployeAsync("guichet.02", Role.Guichetier);
        var autre = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "guichet.02"));
        Assert.Equal(HttpStatusCode.OK, (await autre.PostAsync("api/guichet/caisse/ouvrir",
            UsineApi.Xml("<OuvertureCaisse><FondsOuverture>5000000</FondsOuverture></OuvertureCaisse>"))).StatusCode);

        Assert.Equal("Executee", await StatutAsync(await RetraitAsync(c, 700_000m)));
        Assert.Equal("EnAttente", await StatutAsync(await RetraitAsync(c, 700_000m, autre)));
    }

    [Fact]
    public async Task Depots_et_retraits_se_cumulent_chacun_de_leur_cote()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();

        Assert.Equal("Executee", await StatutAsync(await RetraitAsync(c, 900_000m)));
        Assert.Equal("Executee", await StatutAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 900_000m)));
    }

    [Fact]
    public async Task Une_operation_en_attente_compte_mais_plus_une_fois_rejetee()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();
        Assert.Equal("EnAttente", await StatutAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 2_000_000m, OutilsGuichet.MotifLong)));
        Assert.Equal("EnAttente", await StatutAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 100_000m)));

        var attente = await UsineApi.LireXmlAsync(await c.Comptable.GetAsync("api/transactions/en-attente"));
        foreach (var id in attente.Elements().Select(e => UsineApi.Valeur(e, "Id")))
            Assert.Equal(HttpStatusCode.OK, (await c.Comptable.PostAsync($"api/transactions/{id}/rejeter",
                UsineApi.Xml("<Rejet><Motif>Origine des fonds non justifiée au dossier.</Motif></Rejet>"))).StatusCode);

        Assert.Equal("Executee", await StatutAsync(await c.OperationAsync(Guid.NewGuid(), "Depot", 900_000m)));
    }

    [Fact]
    public async Task Le_cumul_repart_de_zero_le_lendemain()
    {
        await using var c = await ContexteGuichet.CreerAsync(5_000_000m);
        await c.OuvrirEtVerifierAsync();
        Assert.Equal("Executee", await StatutAsync(await RetraitAsync(c, 900_000m)));

        // L'opération passe à la veille (avancer l'horloge d'un jour ferait expirer le jeton de 8 h).
        await c.Usine.BaseAsync(async db =>
        {
            var hier = await db.Transactions.SingleAsync();
            hier.DateOperation = hier.DateOperation.AddDays(-1);
            return await db.SaveChangesAsync();
        });

        Assert.Equal("Executee", await StatutAsync(await RetraitAsync(c, 900_000m)));
    }
}
