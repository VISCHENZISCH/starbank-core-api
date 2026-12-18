using System.Net;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Auth;

public class ConnexionTests
{
    [Fact]
    public async Task Mauvais_mot_de_passe_refuse_en_401()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);

        var r = await usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml("<Connexion><Login>rh.01</Login><MotDePasse>faux-mot-de-passe</MotDePasse></Connexion>"));

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Erreur_metier_en_problemdetails_xml_avec_detail()
    {
        await using var usine = new UsineApi();
        var rh = await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var jeton = await JetonAsync(usine, "rh.01");

        var r = await usine.ClientXml(jeton).PostAsync($"api/employes/{rh.Id}/desactiver",
            UsineApi.Xml("<ChangementEtat><Motif>Désactivation de mon propre compte, test.</Motif></ChangementEtat>"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        var probleme = await UsineApi.LireXmlAsync(r);
        Assert.Equal("problem", probleme.Name.LocalName);
        Assert.Contains("propre compte", UsineApi.Valeur(probleme, "detail"));
    }

    /// <summary>Jeton complet de l'employé : mot de passe puis second facteur.</summary>
    internal static Task<string> JetonAsync(UsineApi usine, string login) => usine.ConnexionCompleteAsync(login);
}
