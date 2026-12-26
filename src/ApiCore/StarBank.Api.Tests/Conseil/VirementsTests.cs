using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Guichet;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Transactions;
using StarBank.Domain.Entities;

namespace StarBank.Api.Tests.Conseil;

/// <summary>Virement saisi à l'écran : bénéficiaire donné par son numéro de compte et son nom, clé contre les doubles envois.</summary>
public class VirementsTests
{
    private static Task<HttpResponseMessage> VirerAsync(HttpClient client, Compte source, string numero, string nom, decimal montant = 10_000m, Guid? cle = null) =>
        client.PostAsync("api/transactions", UsineApi.Xml("<NouvelleTransaction><Type>Virement</Type>"
            + $"<Montant>{ContexteGuichet.Nombre(montant)}</Montant><Libelle>Loyer de janvier</Libelle><CompteSourceId>{source.Id}</CompteSourceId>"
            + $"<NumeroCompteDestination>{numero}</NumeroCompteDestination><NomBeneficiaire>{nom}</NomBeneficiaire>"
            + (cle is null ? "" : $"<Cle>{cle}</Cle>") + "</NouvelleTransaction>"));

    [Fact]
    public async Task Le_numero_et_le_nom_doivent_aller_ensemble_et_le_refus_ne_dit_pas_lequel_est_faux()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, mien) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 0m);

        var mauvaisNom = await OutilsGuichet.RefusAsync(await VirerAsync(c.ConseilA, mien, autre.NumeroCompte, "Koffi Adjovi"));
        var mauvaisNumero = await OutilsGuichet.RefusAsync(await VirerAsync(c.ConseilA, mien, "SB-0000-0000-00", "Awa Houénou"));
        Assert.Equal(TransactionService.CodeBeneficiaireInconnu, mauvaisNom.Code);
        Assert.Equal(mauvaisNom, mauvaisNumero);
        Assert.Equal(HttpStatusCode.BadRequest, (await VirerAsync(c.ConseilA, mien, autre.NumeroCompte, " ")).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await VirerAsync(c.ConseilA, mien, autre.NumeroCompte, "HOUENOU awa")).StatusCode);
        var virement = await c.Usine.BaseAsync(db => db.Transactions.SingleAsync());
        Assert.Equal((mien.Id, (Guid?)autre.Id, c.A.Id), (virement.CompteSourceId, virement.CompteDestinationId, virement.EmployeId));
    }

    [Fact]
    public async Task Un_double_envoi_ne_fait_qu_un_virement()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, mien) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 0m);
        var cle = Guid.NewGuid();

        var premier = await UsineApi.LireXmlAsync(await VirerAsync(c.ConseilA, mien, autre.NumeroCompte, "Awa Houénou", cle: cle));
        var second = await UsineApi.LireXmlAsync(await VirerAsync(c.ConseilA, mien, autre.NumeroCompte, "Awa Houénou", cle: cle));
        Assert.Equal(UsineApi.Valeur(premier, "Reference"), UsineApi.Valeur(second, "Reference"));
        Assert.Equal(1, await c.Usine.BaseAsync(db => db.Transactions.CountAsync()));
        Assert.Equal("CleUtilisee", (await OutilsGuichet.RefusAsync(await VirerAsync(c.ConseilA, mien, autre.NumeroCompte, "Awa Houénou", 20_000m, cle))).Code);
    }

    [Fact]
    public async Task Solde_insuffisant_et_compte_bloque_sont_refuses_des_la_saisie()
    {
        await using var c = await ContexteConseil.CreerAsync();
        var (_, mien) = await c.AjouterClientAsync(c.A, "Élodie", "Dossou", solde: 500_000m);
        var (_, autre) = await c.AjouterClientAsync(c.B, "Awa", "Houénou", solde: 0m);
        async Task<string?> Code(decimal montant) =>
            (await OutilsGuichet.RefusAsync(await VirerAsync(c.ConseilA, mien, autre.NumeroCompte, "Awa Houénou", montant))).Code;

        Assert.Equal("SoldeInsuffisant", await Code(500_001m));
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Comptes.SingleAsync(x => x.Id == mien.Id)).Bloque = true;
            return await db.SaveChangesAsync();
        });
        Assert.Equal("CompteBloque", await Code(1_000m));
    }

    [Theory]
    [InlineData("Dossou", true)]
    [InlineData("élodie dossou", true)]
    [InlineData("Dossou Élodie", true)]
    [InlineData("Dossou Marie-Élodie", true)]
    [InlineData("Élodie", false)]
    [InlineData("Dossou Awa", false)]
    [InlineData("", false)]
    public void Nom_du_beneficiaire(string saisi, bool attendu) =>
        Assert.Equal(attendu, TransactionService.NomCorrespond(saisi, new Client { Nom = "DOSSOU", Prenom = "Marie-Élodie" }));
}
