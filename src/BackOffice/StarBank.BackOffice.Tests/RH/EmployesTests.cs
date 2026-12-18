using System.Net;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Tests.Infrastructure;

using StarBank.BackOffice.RH.ApiCore;
using StarBank.BackOffice.RH.Employes;

namespace StarBank.BackOffice.Tests.RH;

public class EmployesVueTests
{
    [Fact]
    public void Matricule_doit_correspondre_au_role()
    {
        var v = VueNouvelEmploye.Valider(new SaisieEmploye("Aïcha Dossou", "GCH-010", "aicha.dossou", "conseil"), false, Guid.NewGuid(), "x");
        Assert.True(v.Erreurs.ContainsKey("Matricule"));
        var ok = VueNouvelEmploye.Valider(new SaisieEmploye("Aïcha Dossou", "cns-010", "aicha.dossou", "conseil"), false, Guid.NewGuid(), "x");
        Assert.NotNull(ok.Demande);
        Assert.Equal("CNS-010", ok.Demande!.Matricule);
    }

    [Fact]
    public void Seul_un_administrateur_attribue_le_role_administrateur()
    {
        Assert.Null(VueNouvelEmploye.LireRole("admin", false));
        Assert.Equal(RolesApi.Administrateur, VueNouvelEmploye.LireRole("admin", true));
    }

    [Fact]
    public void Mot_de_passe_provisoire_long_et_aleatoire()
    {
        var a = VueNouvelEmploye.MotDePasseProvisoire();
        Assert.True(a.Length >= 12);
        Assert.NotEqual(a, VueNouvelEmploye.MotDePasseProvisoire());
    }
}

public class EmployesIntegrationTests(UsineBackOffice usine) : IClassFixture<UsineBackOffice>
{
    private static string Fiche(int n) => $"/RH/Employes/{FakeEmployesApi.IdDe(n)}";
    private const string Motif = "Fin de contrat au 31 décembre, demande de la direction.";

    [Fact]
    public async Task Liste_des_employes()
    {
        var r = await usine.Client(RolesApi.RH).GetAsync("/RH/Employes");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("CNS-003", html);
        Assert.DoesNotContain(" style=\"", html);
    }

    [Theory]
    [InlineData(RolesApi.Conseiller)]
    [InlineData(RolesApi.Guichetier)]
    [InlineData(RolesApi.Comptable)]
    public async Task Acces_refuse_aux_autres_roles(string role)
    {
        Assert.Equal(HttpStatusCode.Redirect, (await usine.Client(role).GetAsync("/RH/Employes")).StatusCode);
    }

    [Fact]
    public async Task Fiche_et_employe_inconnu()
    {
        var c = usine.Client(RolesApi.RH);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Fiche(1001))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/RH/Employes/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Creation_avec_mot_de_passe_provisoire_affiche_une_seule_fois()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        const string url = "/RH/Employes/Nouveau";
        var jeton = await Formulaires.JetonAsync(c, url);
        var champs = new[] { ("Nom", "Aïcha Dossou"), ("Matricule", "CNS-010"), ("Login", "conseiller.10"), ("Role", "conseil"), ("Cle", Guid.NewGuid().ToString()) };
        var v = await c.PostAsync(url + "?handler=Verifier", Formulaires.Champs(jeton, champs));
        Assert.Contains("fenetre-verification", await v.Content.ReadAsStringAsync());
        var r = await c.PostAsync(url + "?handler=Confirmer", Formulaires.Champs(jeton, champs));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var page = await c.GetAsync(url);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("mot-de-passe-provisoire", html);
        // Aucun cache (ni retour arrière) ne doit garder la page qui montre le mot de passe.
        Assert.Contains("no-store", page.Headers.CacheControl!.ToString());
        Assert.DoesNotContain("mot-de-passe-provisoire", await (await c.GetAsync(url)).Content.ReadAsStringAsync());
        // Même matricule : doublon signalé.
        var d = await c.PostAsync(url + "?handler=Confirmer", Formulaires.Champs(jeton, champs.Take(4).Append(("Cle", Guid.NewGuid().ToString())).ToArray()));
        Assert.Contains("déjà utilisé", await d.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Desactivation_puis_reactivation_avec_motif()
    {
        await using var u = new UsineBackOffice();
        var c = u.Client(RolesApi.RH);
        var fenetre = await (await c.GetAsync(Fiche(1001) + "?decision=desactiver")).Content.ReadAsStringAsync();
        Assert.Contains("fenetre-employe", fenetre);
        var jeton = await Formulaires.JetonAsync(c, Fiche(1001));

        var sans = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "desactiver"), ("Motif", "court")));
        Assert.Contains("Cochez la case pour confirmer.", await sans.Content.ReadAsStringAsync());

        var ok = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "desactiver"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        var re = await c.PostAsync(Fiche(1001), Formulaires.Champs(jeton, ("decision", "reactiver"), ("Motif", Motif), ("Confirme", "true")));
        Assert.Equal(HttpStatusCode.Redirect, re.StatusCode);
    }

    [Fact]
    public async Task Sans_jeton_antiforgery_refuse()
    {
        var r = await usine.Client(RolesApi.RH).PostAsync(Fiche(1001), new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Panne_de_lapi_affiche_letat_derreur()
    {
        await using var u = new UsineBackOffice();
        u.Configuration["ApiCore:Demo:EtatClients"] = "erreur";
        var r = await u.Client(RolesApi.RH).GetAsync("/RH/Employes");
        Assert.Contains("INC-", await r.Content.ReadAsStringAsync());
    }
}
