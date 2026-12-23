using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Abstractions;
using StarBank.Application.Auth;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Infrastructure.Securite;

namespace StarBank.Api.Tests.Auth;

/// <summary>
/// Verrouillage par compte après trop de mots de passe faux, et délai d'enrôlement du second facteur.
/// Chaque test reste sous le quota de 10 tentatives par minute et par adresse IP.
/// </summary>
public class VerrouillageTests
{
    private const string Faux = "Pas-le-bon-mot-de-passe";
    private const string Motif = "Motif de test suffisamment long pour l'audit";

    private static Task<HttpResponseMessage> ConnexionAsync(UsineApi usine, string login, string motDePasse) =>
        usine.ClientXml().PostAsync("api/auth/connexion",
            UsineApi.Xml($"<Connexion><Login>{login}</Login><MotDePasse>{motDePasse}</MotDePasse></Connexion>"));

    private static Task<Employe> LireAsync(UsineApi usine, string login) =>
        usine.BaseAsync(db => db.Employes.AsNoTracking().SingleAsync(e => e.Login == login));

    private static async Task<string?> DetailAsync(HttpResponseMessage r) =>
        UsineApi.Valeur(await UsineApi.LireXmlAsync(r), "detail");

    [Fact]
    public async Task Cinq_mots_de_passe_faux_verrouillent_le_compte_meme_avec_le_bon_mot_de_passe()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        for (var i = 1; i < AuthService.MaxEchecsMotDePasse; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await ConnexionAsync(usine, "guichet.01", Faux)).StatusCode);
        var cinquieme = await ConnexionAsync(usine, "guichet.01", Faux);

        Assert.Equal(HttpStatusCode.Forbidden, cinquieme.StatusCode);
        Assert.Contains("compte verrouillé 15 minutes", await DetailAsync(cinquieme));
        var bon = await ConnexionAsync(usine, "guichet.01", UsineApi.MotDePasse);
        Assert.Equal(HttpStatusCode.Forbidden, bon.StatusCode);
        Assert.Contains("compte verrouillé 15 minutes", await DetailAsync(bon));
    }

    [Fact]
    public async Task Le_verrouillage_tombe_apres_quinze_minutes()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier,
            e => e.VerrouilleJusqua = usine.Horloge.GetUtcNow().UtcDateTime + AuthService.DureeVerrouillage);
        Assert.Equal(HttpStatusCode.Forbidden, (await ConnexionAsync(usine, "guichet.01", UsineApi.MotDePasse)).StatusCode);

        usine.Horloge.Avancer(AuthService.DureeVerrouillage + TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.OK, (await ConnexionAsync(usine, "guichet.01", UsineApi.MotDePasse)).StatusCode);
        var employe = await LireAsync(usine, "guichet.01");
        Assert.Null(employe.VerrouilleJusqua);
        Assert.Equal(0, employe.EchecsMotDePasse);
    }

    [Fact]
    public async Task Un_mot_de_passe_juste_remet_le_compteur_a_zero()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        for (var i = 0; i < 3; i++)
            await ConnexionAsync(usine, "guichet.01", Faux);
        Assert.Equal(3, (await LireAsync(usine, "guichet.01")).EchecsMotDePasse);

        Assert.Equal(HttpStatusCode.OK, (await ConnexionAsync(usine, "guichet.01", UsineApi.MotDePasse)).StatusCode);

        Assert.Equal(0, (await LireAsync(usine, "guichet.01")).EchecsMotDePasse);
        // Les quatre essais suivants ne verrouillent donc pas.
        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await ConnexionAsync(usine, "guichet.01", Faux)).StatusCode);
    }

    [Fact]
    public async Task Un_login_inconnu_reste_un_refus_d_identifiants()
    {
        await using var usine = new UsineApi();

        for (var i = 0; i < AuthService.MaxEchecsMotDePasse + 1; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await ConnexionAsync(usine, "inconnu.01", Faux)).StatusCode);
    }

    [Fact]
    public async Task La_reinitialisation_du_mot_de_passe_leve_le_verrouillage()
    {
        await using var usine = new UsineApi();
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e =>
        {
            e.SecondFacteurActif = true;
            e.EchecsMotDePasse = 2;
            e.VerrouilleJusqua = usine.Horloge.GetUtcNow().UtcDateTime.AddMinutes(15);
        });
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var rh = await usine.ConnexionCompleteAsync("rh.01");

        var r = await usine.ClientXml(rh).PostAsync($"api/employes/{cible.Id}/reinitialiser-mot-de-passe",
            UsineApi.Xml($"<Reinitialisation><NouveauMotDePasse>Provisoire-2026-abcd</NouveauMotDePasse><Motif>{Motif}</Motif></Reinitialisation>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var employe = await LireAsync(usine, "guichet.01");
        Assert.Null(employe.VerrouilleJusqua);
        Assert.Equal(0, employe.EchecsMotDePasse);
    }

    [Fact]
    public async Task Un_compte_cree_a_soixante_douze_heures_pour_enroler_son_second_facteur()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("rh.01", Role.RH);
        var rh = await usine.ConnexionCompleteAsync("rh.01");
        var creation = await usine.ClientXml(rh).PostAsync("api/employes", UsineApi.Xml(
            "<NouvelEmploye><Matricule>GUI0042</Matricule><Nom>Awa Nouvelle</Nom><Login>guichet.42</Login>" +
            "<MotDePasse>Provisoire-2026-abcd</MotDePasse><Role>Guichetier</Role></NouvelEmploye>"));
        Assert.Equal(HttpStatusCode.Created, creation.StatusCode);

        var employe = await LireAsync(usine, "guichet.42");
        Assert.Equal(usine.Horloge.GetUtcNow().UtcDateTime + Employe.DelaiEnrolement, employe.EnrolementAvantLe);

        usine.Horloge.Avancer(Employe.DelaiEnrolement + TimeSpan.FromSeconds(1));
        var tardive = await ConnexionAsync(usine, "guichet.42", "Provisoire-2026-abcd");

        Assert.Equal(HttpStatusCode.Forbidden, tardive.StatusCode);
        Assert.Contains("Délai d'enrôlement du second facteur dépassé", await DetailAsync(tardive));
    }

    [Fact]
    public async Task L_enrolement_confirme_efface_le_delai()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e => e.OuvrirEnrolement(usine.Horloge.GetUtcNow().UtcDateTime));

        await usine.ConnexionCompleteAsync("guichet.01");

        var employe = await LireAsync(usine, "guichet.01");
        Assert.True(employe.SecondFacteurActif);
        Assert.Null(employe.EnrolementAvantLe);
    }

    [Fact]
    public async Task La_reinitialisation_du_second_facteur_ouvre_un_nouveau_delai()
    {
        await using var usine = new UsineApi();
        var cible = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier,
            e => e.EnrolementAvantLe = usine.Horloge.GetUtcNow().UtcDateTime.AddHours(-1));
        Assert.Equal(HttpStatusCode.Forbidden, (await ConnexionAsync(usine, "guichet.01", UsineApi.MotDePasse)).StatusCode);
        await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var admin = await usine.ConnexionCompleteAsync("admin.01");

        var r = await usine.ClientXml(admin).PostAsync($"api/employes/{cible.Id}/reinitialiser-second-facteur",
            UsineApi.Xml($"<ChangementEtat><Motif>{Motif}</Motif></ChangementEtat>"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ConnexionAsync(usine, "guichet.01", UsineApi.MotDePasse)).StatusCode);
    }

    // ---------- Essais simultanés et re-saisie du mot de passe ----------

    /// <summary>Compte les mots de passe réellement comparés à une vraie empreinte.</summary>
    private sealed class HasherCompteur(IMotDePasseHasher reel) : IMotDePasseHasher
    {
        private int _verifications;
        public int Verifications => _verifications;
        public string Hasher(string motDePasse) => reel.Hasher(motDePasse);
        public bool Verifier(string? hash, string motDePasse)
        {
            if (hash is not null) Interlocked.Increment(ref _verifications);
            return reel.Verifier(hash, motDePasse);
        }
    }

    [Fact]
    public async Task Une_rafale_de_mots_de_passe_faux_ne_verifie_jamais_plus_d_essais_qu_elle_n_en_compte()
    {
        var compteur = new HasherCompteur(new MotDePasseHasher());
        await using var usine = new UsineApi
        {
            ServicesSupplementaires = s => { s.RemoveAll<IMotDePasseHasher>(); s.AddSingleton<IMotDePasseHasher>(compteur); }
        };
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ConnexionAsync(usine, "guichet.01", Faux)));

        Assert.InRange(compteur.Verifications, 1, AuthService.MaxEchecsMotDePasse);
        Assert.Equal((await LireAsync(usine, "guichet.01")).EchecsMotDePasse, compteur.Verifications);
    }

    [Fact]
    public async Task La_resaisie_du_mot_de_passe_compte_pour_le_verrouillage()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var http = usine.ClientXml(await usine.ConnexionCompleteAsync("guichet.01"));
        async Task<string?> VerifierAsync(string motDePasse) => UsineApi.Valeur(await UsineApi.LireXmlAsync(
            await http.PostAsync("api/auth/verification", UsineApi.Xml($"<Verification><MotDePasse>{motDePasse}</MotDePasse></Verification>"))), "Valide");

        Assert.Equal("true", await VerifierAsync(UsineApi.MotDePasse));
        for (var i = 0; i < AuthService.MaxEchecsMotDePasse; i++) Assert.Equal("false", await VerifierAsync(Faux));

        Assert.NotNull((await LireAsync(usine, "guichet.01")).VerrouilleJusqua);
        Assert.Equal("false", await VerifierAsync(UsineApi.MotDePasse)); // verrouillé : le bon mot de passe n'est pas confirmé
    }

    [Fact]
    public async Task Un_second_facteur_bloque_n_empeche_pas_la_remise_a_zero_du_compteur()
    {
        await using var usine = new UsineApi();
        await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier, e =>
        {
            e.EchecsMotDePasse = 4;
            e.EchecsSecondFacteur = AuthService.MaxEchecsSecondFacteur;
        });

        Assert.Equal(HttpStatusCode.Forbidden, (await ConnexionAsync(usine, "guichet.01", UsineApi.MotDePasse)).StatusCode);

        Assert.Equal(0, (await LireAsync(usine, "guichet.01")).EchecsMotDePasse);
    }
}
