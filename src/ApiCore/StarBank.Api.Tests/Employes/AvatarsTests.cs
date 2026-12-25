using System.Net;
using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Avatars;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Employes;

public class AvatarsTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private static StringContent Photo(byte[] octets) =>
        UsineApi.Xml($"<NouvellePhoto><Contenu>{Convert.ToBase64String(octets)}</Contenu></NouvellePhoto>");

    private static StringContent Dessin(string nom) => UsineApi.Xml($"<ChoixDessin><Dessin>{nom}</Dessin></ChoixDessin>");

    private static async Task<(Employe Employe, HttpClient Client)> ConnecterAsync(UsineApi usine, string login, Role role)
    {
        var employe = await usine.AjouterEmployeAsync(login, role);
        return (employe, usine.ClientXml(await ConnexionTests.JetonAsync(usine, login)));
    }

    [Theory]
    [InlineData(Role.Guichetier)]
    [InlineData(Role.Administrateur)]
    public async Task Chacun_change_son_image_et_ses_collegues_la_voient(Role role)
    {
        await using var usine = new UsineApi();
        var (moi, client) = await ConnecterAsync(usine, "moi", role);
        var (_, collegue) = await ConnecterAsync(usine, "collegue", Role.Comptable);

        Assert.Empty((await UsineApi.LireXmlAsync(await collegue.GetAsync("api/avatars"))).Elements());
        Assert.Equal(HttpStatusCode.NotFound, (await collegue.GetAsync($"api/avatars/{moi.Id}/photo")).StatusCode);

        var envoi = await client.PutAsync("api/avatars/moi/photo", Photo(Jpeg));
        Assert.Equal(HttpStatusCode.OK, envoi.StatusCode);
        var premiere = UsineApi.Valeur(await UsineApi.LireXmlAsync(envoi), "Version");
        var photo = await UsineApi.LireXmlAsync(await collegue.GetAsync($"api/avatars/{moi.Id}/photo"));
        Assert.Equal("image/jpeg", UsineApi.Valeur(photo, "Type"));
        Assert.Equal(Jpeg, Convert.FromBase64String(UsineApi.Valeur(photo, "Contenu")!));

        // Un dessin remplace la photo, qui est effacée de la base.
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync("api/avatars/moi/dessin", Dessin("pigeon-gris"))).StatusCode);
        var ligne = (await UsineApi.LireXmlAsync(await collegue.GetAsync("api/avatars"))).Elements().Single();
        Assert.Equal((moi.Id.ToString(), "pigeon-gris"), (UsineApi.Valeur(ligne, "EmployeId"), UsineApi.Valeur(ligne, "Dessin")));
        Assert.NotEqual(premiere, UsineApi.Valeur(ligne, "Version"));
        Assert.Null((await usine.BaseAsync(db => db.Avatars.SingleAsync())).Photo);
    }

    [Fact]
    public async Task Une_photo_trop_lourde_ou_d_un_autre_format_est_refusee()
    {
        await using var usine = new UsineApi();
        var (_, client) = await ConnecterAsync(usine, "moi", Role.RH);

        foreach (var octets in new[] { "<svg onload='x'/>"u8.ToArray(), [.. Jpeg, .. new byte[AvatarService.OctetsMax]] })
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PutAsync("api/avatars/moi/photo", Photo(octets))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsync("api/avatars/moi/dessin", Dessin("../etc"))).StatusCode);
        Assert.Equal(0, await usine.BaseAsync(db => db.Avatars.CountAsync()));
    }

    [Fact]
    public async Task Sans_connexion_aucune_image()
    {
        await using var usine = new UsineApi();
        Assert.Equal(HttpStatusCode.Unauthorized, (await usine.ClientXml().GetAsync("api/avatars")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await usine.ClientXml().PutAsync("api/avatars/moi/photo", Photo(Jpeg))).StatusCode);
    }

    [Fact]
    public void Le_type_vient_des_octets()
    {
        Assert.Equal("image/png", AvatarService.TypeImage([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
        Assert.Equal("image/webp", AvatarService.TypeImage("RIFF0000WEBPVP8 "u8));
        Assert.Null(AvatarService.TypeImage([]));
    }
}
