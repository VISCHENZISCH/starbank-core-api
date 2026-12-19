using System.Net;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Guichet;

/// <summary>Côté Conseil : pièce d'identité du client (empreinte et 4 derniers caractères, jamais le numéro).</summary>
public class PieceClientTests
{
    private static async Task<(UsineApi Usine, HttpClient Conseiller)> PreparerAsync()
    {
        var usine = new UsineApi();
        await usine.AjouterEmployeAsync("conseil.01", Role.Conseiller);
        return (usine, usine.ClientXml(await ConnexionTests.JetonAsync(usine, "conseil.01")));
    }

    [Fact]
    public async Task Un_nouveau_client_peut_porter_un_type_et_une_piece()
    {
        var (usine, conseiller) = await PreparerAsync();
        await using var _ = usine;

        var reponse = await conseiller.PostAsync("api/clients", UsineApi.Xml(
            "<NouveauClient><Nom>Atlantique</Nom><Prenom>SARL</Prenom><Type>Professionnel</Type><Rccm>RB/COT/21 B 1234</Rccm>"
            + "<TypePiece>CarteConsulaire</TypePiece><NumeroPiece>cc-9988 7766</NumeroPiece>"
            + "<TypeComptePrincipal>Professionnel</TypeComptePrincipal><Devise>XOF</Devise></NouveauClient>"));

        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        var texte = await reponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("99887766", texte);
        Assert.DoesNotContain("mpreinte", texte);
        var xml = XElement.Parse(texte);
        Assert.Equal("Professionnel", UsineApi.Valeur(xml, "Type"));
        Assert.Equal("CarteConsulaire", UsineApi.Valeur(xml, "TypePiece"));
        Assert.Equal("7766", UsineApi.Valeur(xml, "PieceFin"));

        var client = await usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync());
        Assert.NotNull(client.PieceEmpreinte);
        Assert.DoesNotContain("99887766", client.PieceEmpreinte);
        Assert.Equal("sarl atlantique", client.NomRecherche);
    }

    [Fact]
    public async Task Un_client_cree_sans_type_est_un_particulier()
    {
        var (usine, conseiller) = await PreparerAsync();
        await using var _ = usine;

        var reponse = await conseiller.PostAsync("api/clients", UsineApi.Xml(
            "<NouveauClient><Nom>Dossou</Nom><Prenom>Élodie</Prenom><TypePiece>Passeport</TypePiece><NumeroPiece>AB123456</NumeroPiece><Devise>XOF</Devise></NouveauClient>"));

        Assert.Equal(HttpStatusCode.Created, reponse.StatusCode);
        var xml = await UsineApi.LireXmlAsync(reponse);
        Assert.Equal("Particulier", UsineApi.Valeur(xml, "Type"));
        Assert.Equal("3456", UsineApi.Valeur(xml, "PieceFin"));
        var client = await usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync());
        Assert.Equal("elodie dossou", client.NomRecherche);
    }

    [Theory]
    [InlineData("<TypePiece>Passeport</TypePiece>")]
    [InlineData("<NumeroPiece>AB123456</NumeroPiece>")]
    [InlineData("<TypePiece>Passeport</TypePiece><NumeroPiece>AB-1</NumeroPiece>")]
    [InlineData("<TypePiece>Passeport</TypePiece><NumeroPiece>ab 1-2</NumeroPiece>")]
    public async Task Type_et_numero_de_piece_vont_ensemble_et_ont_une_longueur_valide(string piece)
    {
        var (usine, conseiller) = await PreparerAsync();
        await using var _ = usine;

        var reponse = await conseiller.PostAsync("api/clients", UsineApi.Xml(
            $"<NouveauClient><Nom>Dossou</Nom><Prenom>Élodie</Prenom>{piece}<Devise>XOF</Devise></NouveauClient>"));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
    }

    [Fact]
    public async Task Renseigner_la_piece_d_un_client_existant_repond_204_et_permet_le_retrait()
    {
        await using var c = await ContexteGuichet.CreerAsync(500_000m);
        var autre = await c.Usine.AjouterCompteAsync("Koffi", "Zinsou", 500_000m);
        var employe = await c.Usine.AjouterEmployeAsync("conseil.01", Role.Conseiller);
        var conseiller = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "conseil.01"));
        await c.OuvrirEtVerifierAsync();
        // Un conseiller ne renseigne la pièce que d'un client de son portefeuille (404 sinon).
        var horsPortefeuille = await conseiller.PutAsync($"api/clients/{autre.ClientId}/piece",
            UsineApi.Xml("<PieceClient><Type>CarteIdentite</Type><Numero>ci 4821</Numero></PieceClient>"));
        Assert.Equal(HttpStatusCode.NotFound, horsPortefeuille.StatusCode);
        await c.Usine.BaseAsync(async db =>
        {
            (await db.Clients.SingleAsync(x => x.Id == autre.ClientId)).ConseillerId = employe.Id;
            return await db.SaveChangesAsync();
        });

        var reponse = await conseiller.PutAsync($"api/clients/{autre.ClientId}/piece",
            UsineApi.Xml("<PieceClient><Type>CarteIdentite</Type><Numero>ci 4821</Numero></PieceClient>"));

        Assert.Equal(HttpStatusCode.NoContent, reponse.StatusCode);
        var compte = await UsineApi.LireXmlAsync(await c.Guichet.GetAsync($"api/guichet/comptes/{autre.NumeroCompte}"));
        Assert.Equal("CarteIdentite", UsineApi.Valeur(compte, "TypePiece"));
        Assert.Equal("4821", UsineApi.Valeur(compte, "PieceFin"));

        var retrait = await c.Guichet.PostAsync("api/guichet/operations", UsineApi.Xml(
            $"<OperationGuichet><Cle>{Guid.NewGuid()}</Cle><NumeroCompte>{autre.NumeroCompte}</NumeroCompte>"
            + "<Sens>Retrait</Sens><Montant>50000</Montant><Piece><Type>CarteIdentite</Type><Numero>CI4821</Numero></Piece></OperationGuichet>"));
        Assert.Equal(HttpStatusCode.Created, retrait.StatusCode);

        var journal = await c.Usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().ToListAsync());
        Assert.DoesNotContain(journal, j => (j.Ressource + j.Action + j.Motif).Contains("4821"));
    }

    [Theory]
    [InlineData("<PieceClient><Numero>AB123456</Numero></PieceClient>")]
    [InlineData("<PieceClient></PieceClient>")]
    public async Task Une_piece_sans_type_est_refusee_en_400_et_n_est_pas_enregistree_comme_carte_d_identite(string corps)
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.Usine.AjouterEmployeAsync("conseil.01", Role.Conseiller);
        var conseiller = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "conseil.01"));

        var reponse = await conseiller.PutAsync($"api/clients/{c.Compte.ClientId}/piece", UsineApi.Xml(corps));

        Assert.Equal(HttpStatusCode.BadRequest, reponse.StatusCode);
        var client = await c.Usine.BaseAsync(db => db.Clients.AsNoTracking().SingleAsync(x => x.Id == c.Compte.ClientId));
        Assert.Equal(TypePiece.Passeport, client.TypePiece); // pièce précédente intacte
    }

    [Fact]
    public async Task La_piece_d_un_client_inconnu_est_introuvable_et_reservee_au_conseil()
    {
        await using var c = await ContexteGuichet.CreerAsync();
        await c.Usine.AjouterEmployeAsync("conseil.01", Role.Conseiller);
        var conseiller = c.Usine.ClientXml(await ConnexionTests.JetonAsync(c.Usine, "conseil.01"));
        const string corps = "<PieceClient><Type>Passeport</Type><Numero>AB123456</Numero></PieceClient>";

        Assert.Equal(HttpStatusCode.NotFound, (await conseiller.PutAsync($"api/clients/{Guid.NewGuid()}/piece", UsineApi.Xml(corps))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Guichet.PutAsync($"api/clients/{c.Compte.ClientId}/piece", UsineApi.Xml(corps))).StatusCode);
    }
}
