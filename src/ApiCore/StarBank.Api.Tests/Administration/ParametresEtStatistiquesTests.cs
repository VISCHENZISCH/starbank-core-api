using System.Net;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Administration;

public class ParametresEtStatistiquesTests
{
    private static async Task<(UsineApi Usine, string Jeton)> AdministrateurAsync(Action<UsineApi>? reglage = null)
    {
        var usine = new UsineApi();
        reglage?.Invoke(usine);
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        return (usine, await usine.ConnexionCompleteAsync("admin.01"));
    }

    // ---------- Paramètres ----------

    [Fact]
    public async Task Les_parametres_sont_ceux_que_l_api_applique()
    {
        var (usine, jeton) = await AdministrateurAsync(u =>
        {
            u.Configuration["Guichet:SeuilValidation"] = "750000.50";
            u.Configuration["Jwt:DureeMinutes"] = "45";
        });
        await using var _ = usine;

        var r = await usine.ClientXml(jeton).GetAsync("api/admin/parametres");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var racine = await UsineApi.LireXmlAsync(r);
        Assert.Equal("Parametres", racine.Name.LocalName);
        var parCle = racine.Elements("Parametre").ToDictionary(p => p.Element("Cle")!.Value);
        Assert.Equal("750000.50", parCle["Guichet:SeuilValidation"].Element("Valeur")!.Value);
        Assert.Equal("45", parCle["Jwt:DureeMinutes"].Element("Valeur")!.Value);
        Assert.Equal("1000", parCle["Guichet:MontantMinimum"].Element("Valeur")!.Value);
        Assert.Equal("50000000", parCle["Guichet:MontantMaximum"].Element("Valeur")!.Value);
        Assert.Equal("100000000", parCle["Guichet:FondsMaximum"].Element("Valeur")!.Value);
        Assert.Equal("10000", parCle["Code:Comptes:DepotInitialMinimum"].Element("Valeur")!.Value);
        Assert.Equal("100000000", parCle["Code:Comptes:DepotInitialMaximum"].Element("Valeur")!.Value);
        Assert.Equal("Comptes", parCle["Code:Comptes:DepotInitialMinimum"].Element("Categorie")!.Value);
        Assert.Equal("5", parCle["Code:SecondFacteur:EchecsMax"].Element("Valeur")!.Value);
        Assert.Equal("10", parCle["Code:Connexion:Tentatives"].Element("Valeur")!.Value);
        Assert.Equal("5", parCle["Code:Connexion:EchecsMotDePasseMax"].Element("Valeur")!.Value);
        Assert.Equal("15", parCle["Code:Connexion:DureeVerrouillageMinutes"].Element("Valeur")!.Value);
        Assert.Equal("72", parCle["Code:SecondFacteur:DelaiEnrolementHeures"].Element("Valeur")!.Value);
        Assert.Equal("24", parCle["Code:AccesEnLigne:DelaiCodeApresChangementCourrielHeures"].Element("Valeur")!.Value);
        Assert.Equal("true", parCle["Courriel:Simulation"].Element("Valeur")!.Value);
        Assert.Equal("8", parCle["Code:Courriel:EssaisMax"].Element("Valeur")!.Value);
        Assert.Equal("12", parCle["Code:MotDePasse:LongueurMin"].Element("Valeur")!.Value);
        Assert.Equal("Guichet", parCle["Guichet:SeuilValidation"].Element("Categorie")!.Value);
        Assert.Equal("Configuration", parCle["Guichet:SeuilValidation"].Element("Source")!.Value);
        Assert.Equal("Configuration", parCle["Jwt:DureeMinutes"].Element("Source")!.Value);
        Assert.Equal("Code", parCle["Code:Connexion:Tentatives"].Element("Source")!.Value);
        Assert.All(parCle, p => Assert.Equal(p.Key.StartsWith("Code:"), p.Value.Element("Source")!.Value == "Code"));
        Assert.All(parCle.Values, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Element("Libelle")!.Value));
            Assert.False(string.IsNullOrWhiteSpace(p.Element("Description")!.Value));
            Assert.False(string.IsNullOrWhiteSpace(p.Element("Valeur")!.Value));
        });
    }

    [Fact]
    public async Task Les_parametres_ne_contiennent_aucun_secret()
    {
        var (usine, jeton) = await AdministrateurAsync();
        await using var _ = usine;

        var texte = await (await usine.ClientXml(jeton).GetAsync("api/admin/parametres")).Content.ReadAsStringAsync();

        // Aucune des trois clés de la configuration de test, ni sous forme de réglage « Cle ».
        foreach (var section in new[] { "Jwt", "SecondFacteur", "Pieces" })
        {
            Assert.DoesNotContain(usine.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()[$"{section}:Cle"]!, texte);
            Assert.DoesNotContain($"<Cle>{section}:Cle</Cle>", texte);
        }
        Assert.DoesNotContain("Host=", texte); // chaîne de connexion
        Assert.DoesNotContain(UsineApi.MotDePasse, texte);
    }

    [Fact]
    public async Task Les_parametres_sont_reserves_a_l_administrateur()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var jeton = await usine.ConnexionCompleteAsync("rh.01");

        Assert.Equal(HttpStatusCode.Forbidden, (await usine.ClientXml(jeton).GetAsync("api/admin/parametres")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await usine.ClientXml().GetAsync("api/admin/parametres")).StatusCode);
    }

    // ---------- Statistiques ----------

    [Fact]
    public async Task Les_statistiques_comptent_les_sessions_ouvertes()
    {
        var (usine, jeton) = await AdministrateurAsync();
        await using var _ = usine;
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var guichet = await usine.ConnexionCompleteAsync("guichet.01");
        await usine.ConnexionCompleteAsync("guichet.01");

        var stats = await UsineApi.LireXmlAsync(await usine.ClientXml(jeton).GetAsync("api/admin/statistiques"));
        Assert.Equal("3", stats.Element("SessionsOuvertes")!.Value);

        await usine.ClientXml(guichet).PostAsync("api/auth/deconnexion", null);
        stats = await UsineApi.LireXmlAsync(await usine.ClientXml(jeton).GetAsync("api/admin/statistiques"));
        Assert.Equal("2", stats.Element("SessionsOuvertes")!.Value);

        usine.Horloge.Avancer(TimeSpan.FromMinutes(59)); // le jeton de l'administrateur tient encore, les autres sessions aussi
        stats = await UsineApi.LireXmlAsync(await usine.ClientXml(jeton).GetAsync("api/admin/statistiques"));
        Assert.Equal("2", stats.Element("SessionsOuvertes")!.Value);
    }

    [Fact]
    public async Task Les_saisies_du_jour_partent_de_minuit_a_l_heure_de_l_agence()
    {
        var (usine, _) = await AdministrateurAsync();
        await using var _ = usine;
        var auteur = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var compte = await usine.AjouterCompteAsync("Awa", "Koffi");

        // Il est 23 h 30 UTC, soit 00 h 30 le lendemain à l'agence : minuit de l'agence était à 23 h 00 UTC.
        var minuitUtc = usine.Horloge.GetUtcNow().UtcDateTime.Date;
        usine.Horloge.Avancer(minuitUtc.AddHours(23).AddMinutes(30) - usine.Horloge.GetUtcNow().UtcDateTime);

        var jeton = await usine.ConnexionCompleteAsync("admin.01"); // jeton émis à l'heure simulée
        await usine.AjouterTransactionAsync(compte, auteur, saisieLe: minuitUtc.AddHours(22).AddMinutes(50)); // veille à l'agence
        await usine.AjouterTransactionAsync(compte, auteur, saisieLe: minuitUtc.AddHours(23).AddMinutes(10)); // aujourd'hui à l'agence
        await usine.AjouterTransactionAsync(compte, auteur, saisieLe: minuitUtc.AddHours(23).AddMinutes(20));

        var stats = await UsineApi.LireXmlAsync(await usine.ClientXml(jeton).GetAsync("api/admin/statistiques"));
        Assert.Equal("2", stats.Element("Transactions")!.Element("SaisiesAujourdhui")!.Value);

        // Une heure plus tard (00 h 30 UTC, 01 h 30 à l'agence) le même jour d'agence compte toujours ces deux saisies,
        // alors que minuit UTC les aurait laissées sur la veille.
        usine.Horloge.Avancer(TimeSpan.FromHours(1));
        jeton = await usine.ConnexionCompleteAsync("admin.01");
        stats = await UsineApi.LireXmlAsync(await usine.ClientXml(jeton).GetAsync("api/admin/statistiques"));
        Assert.Equal("2", stats.Element("Transactions")!.Element("SaisiesAujourdhui")!.Value);

        // Et à 23 h 05 UTC le lendemain (00 h 05 le surlendemain à l'agence), c'est reparti de zéro.
        usine.Horloge.Avancer(TimeSpan.FromHours(22.5));
        jeton = await usine.ConnexionCompleteAsync("admin.01");
        stats = await UsineApi.LireXmlAsync(await usine.ClientXml(jeton).GetAsync("api/admin/statistiques"));
        Assert.Equal("0", stats.Element("Transactions")!.Element("SaisiesAujourdhui")!.Value);
    }
}
