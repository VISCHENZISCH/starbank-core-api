extern alias EspaceClient;
using EspaceClient::StarBank.Portail;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using StarBank.Infrastructure.Persistence;
using Code = EspaceClient::StarBank.Portail.Identite.EmpreinteCode;
using CoteApi = StarBank.Infrastructure.Portail;
using CotePortail = EspaceClient::StarBank.Portail.Donnees;

namespace StarBank.Contrats.Tests;

/// <summary>
/// L'API et le portail décrivent db-portail chacun de leur côté, sans se référencer. Ces tests comparent les deux modèles :
/// une colonne renommée, un état ajouté d'un seul côté ou un texte trop long pour la copie arrêterait CoreSync en production.
/// </summary>
public class PortailContreApiTests
{
    private static IRelationalModel Modele(DbContext contexte)
    {
        using (contexte) return contexte.GetService<IDesignTimeModel>().Model.GetRelationalModel();
    }

    private static readonly IRelationalModel Api = Modele(new CoteApi.PortailDbContext(
        new DbContextOptionsBuilder<CoteApi.PortailDbContext>().UseNpgsql("Host=inutilise").Options));
    private static readonly IRelationalModel Portail = Modele(new CotePortail.PortailDbContext(
        new DbContextOptionsBuilder<CotePortail.PortailDbContext>().UseNpgsql("Host=inutilise").Options));
    private static readonly IRelationalModel Coeur = Modele(new StarBankDbContext(
        new DbContextOptionsBuilder<StarBankDbContext>().UseNpgsql("Host=inutilise").Options));

    private static string Sorte(IColumn c) => c.StoreType.StartsWith("character varying", StringComparison.Ordinal) ? "text" : c.StoreType;
    private static int Longueur(IColumn c) => c.PropertyMappings.First().Property.GetMaxLength() ?? int.MaxValue;

    private static IColumn Colonne(IRelationalModel modele, string? schema, string table, string colonne) =>
        modele.FindTable(table, schema)?.FindColumn(colonne) ?? throw new Xunit.Sdk.XunitException($"{schema}.{table}.{colonne} n'existe pas.");

    [Fact]
    public void Chaque_colonne_utilisee_par_l_API_existe_au_portail_avec_le_meme_type()
    {
        Assert.Equal(6, Api.Tables.Count());
        foreach (var table in Api.Tables)
            foreach (var colonne in table.Columns)
            {
                var autre = Colonne(Portail, table.Schema, table.Name, colonne.Name);
                var nom = $"{table.Schema}.{table.Name}.{colonne.Name}";
                Assert.True(Sorte(colonne) == Sorte(autre), $"{nom} : {colonne.StoreType} pour l'API, {autre.StoreType} au portail");
                Assert.True(colonne.IsNullable == autre.IsNullable, $"{nom} : facultative d'un seul côté");
            }
    }

    [Fact]
    public void L_API_remplit_toutes_les_colonnes_de_la_copie()
    {
        foreach (var table in Portail.Tables.Where(t => t.Schema == "projection"))
        {
            var api = Api.FindTable(table.Name, table.Schema);
            Assert.True(api is not null, $"projection.{table.Name} est inconnue de l'API");
            Assert.Equal(table.Columns.Select(c => c.Name).Order(), api.Columns.Select(c => c.Name).Order());
            Assert.Equal(table.PrimaryKey!.Columns.Select(c => c.Name), api.PrimaryKey!.Columns.Select(c => c.Name));
        }
    }

    /// <summary>Un texte admis dans la base de l'API doit tenir dans sa copie, et une demande du site dans la base de l'API.</summary>
    [Theory]
    [InlineData("Clients", "NumeroClient", "Clients", "NumeroClient")]
    [InlineData("Clients", "Prenom", "Clients", "Prenom")]
    [InlineData("Clients", "Nom", "Clients", "Nom")]
    [InlineData("Comptes", "NumeroCompte", "Comptes", "Numero")]
    [InlineData("Comptes", "Intitule", "Comptes", "Intitule")]
    [InlineData("Comptes", "Devise", "Comptes", "Devise")]
    [InlineData("Transactions", "Reference", "Operations", "Reference")]
    [InlineData("Transactions", "Libelle", "Operations", "Libelle")]
    public void Les_textes_de_l_API_tiennent_dans_la_copie(string table, string colonne, string copie, string colonneCopie)
    {
        var (source, cible) = (Longueur(Colonne(Coeur, null, table, colonne)), Longueur(Colonne(Portail, "projection", copie, colonneCopie)));
        Assert.True(source <= cible, $"{table}.{colonne} admet {source} caractères, sa copie {cible}");
    }

    [Theory]
    [InlineData("Reference", "Reference")]
    [InlineData("Pays", "Pays")]
    [InlineData("Prenom", "Prenom")]
    [InlineData("Nom", "Nom")]
    [InlineData("Courriel", "Email")]
    [InlineData("Telephone", "Telephone")]
    [InlineData("Ville", "Ville")]
    [InlineData("VersionAccords", "VersionAccords")]
    public void Les_demandes_du_site_tiennent_dans_la_base_de_l_API(string colonne, string colonneApi)
    {
        var (source, cible) = (Longueur(Colonne(Portail, "demandes", "Ouvertures", colonne)), Longueur(Colonne(Coeur, null, "DemandesOuverture", colonneApi)));
        Assert.True(source <= cible, $"{colonne} admet {source} caractères au portail, {cible} dans l'API");
    }

    [Theory]
    [InlineData(typeof(StarBank.Domain.Enums.EtatAcces), typeof(CotePortail.EtatAcces))]
    [InlineData(typeof(StarBank.Domain.Enums.TypeCompte), typeof(CotePortail.TypeCompte))]
    [InlineData(typeof(StarBank.Domain.Enums.TypeTransaction), typeof(CotePortail.TypeOperation))]
    [InlineData(typeof(StarBank.Domain.Enums.Civilite), typeof(CotePortail.Civilite))]
    public void Les_etats_ecrits_en_toutes_lettres_sont_les_memes(Type api, Type portail) =>
        Assert.Equal(Enum.GetNames(api).Order(), Enum.GetNames(portail).Order());

    [Fact]
    public void Un_code_envoye_par_l_API_est_reconnu_par_le_portail()
    {
        var cle = Convert.ToBase64String(Enumerable.Range(7, 32).Select(i => (byte)i).ToArray());
        var client = Guid.NewGuid();
        var api = new CoteApi.EmpreinteCode(Options.Create(new CoteApi.PortailOptions { CleCodes = cle }), null!);
        var portail = new Code(Options.Create(new PortailOptions { CleCodes = cle }));

        Assert.True(portail.Correspond(client, "482913", api.Calculer(client, "482913")));
        Assert.False(portail.Correspond(client, "482914", api.Calculer(client, "482913")));
        Assert.False(portail.Correspond(Guid.NewGuid(), "482913", api.Calculer(client, "482913")));
    }
}
