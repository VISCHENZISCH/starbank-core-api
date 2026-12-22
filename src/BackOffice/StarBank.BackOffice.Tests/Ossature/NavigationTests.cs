using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Modules;
using StarBank.BackOffice.Navigation;
using StarBank.BackOffice.Tests.Infrastructure;

namespace StarBank.BackOffice.Tests.Ossature;

public class NavigationTests
{
    [Theory]
    [InlineData("/Conseil/Clients", "/Conseil/Clients", true)]
    [InlineData("/Conseil/Clients/6f1c2a4e-0000-4000-8000-000000000231", "/Conseil/Clients", true)]
    [InlineData("/Conseil/Clients/OuvrirCompte", "/Conseil/Clients", true)]
    [InlineData("/Conseil/ClientsArchives", "/Conseil/Clients", false)]
    [InlineData("/", "/", true)]
    [InlineData("/Conseil/Clients", "/", false)]
    [InlineData("/AVenir", "/AVenir?ecran=Comptes", true)]
    public void Lien_courant(string chemin, string url, bool attendu) =>
        Assert.Equal(attendu, ConstructeurMenu.EstCourant(chemin, url));

    [Fact]
    public void Expiration_de_session_au_format_de_la_maquette()
    {
        var maintenant = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.Zero);
        Assert.Equal("Expire dans 6 h 12", ConstructeurMenu.ExpireDans(maintenant.AddHours(6).AddMinutes(12), maintenant));
        Assert.Equal("Expire dans 5 min", ConstructeurMenu.ExpireDans(maintenant.AddMinutes(4).AddSeconds(30), maintenant));
        Assert.Equal("Session expirée", ConstructeurMenu.ExpireDans(maintenant.AddMinutes(-1), maintenant));
    }

    [Theory]
    [InlineData("Adjoa Hounkpè", "AH", "A. Hounkpè")]
    [InlineData("Koffi", "KO", "Koffi")]
    public void Initiales_et_nom_court(string nom, string initiales, string court)
    {
        Assert.Equal(initiales, Revendications.Initiales(nom));
        Assert.Equal(court, Revendications.NomCourt(nom));
    }

    [Fact]
    public void Pagination_comme_la_maquette()
    {
        var p = new Pagination(1, 8, 248, n => $"?page={n}");
        Assert.Equal(31, p.NombrePages);
        Assert.Equal(new int?[] { 1, 2, 3, null, 31 }, p.Numeros());
        Assert.Equal(new int?[] { 1, null, 14, 15, 16, null, 31 }, new Pagination(15, 8, 248, _ => "").Numeros());
        Assert.Equal(new int?[] { 1 }, new Pagination(1, 8, 0, _ => "").Numeros());
    }

    [Fact]
    public void Les_cinq_modules_sont_decouverts_avec_une_policy_connue()
    {
        var modules = DecouverteModules.Charger();
        Assert.Equal(["Guichet", "Conseil", "Comptabilite", "RH", "Administration"], modules.Select(m => m.Nom));
        Assert.All(modules, m => Assert.Contains(m.PolicyRequise, NomsPolicies.Toutes));
        Assert.All(modules.SelectMany(m => m.Menu.Concat(m.Raccourcis)), e => Assert.True(Icones.Existe(e.Icone), e.Icone));
    }

    [Theory]
    [InlineData("/AccesRefuse", 403, "Ce module n'est pas ouvert à votre rôle")]
    [InlineData("/page-inexistante", 404, "Page introuvable")]
    [InlineData("/AVenir?ecran=Aide", 200, "Cet écran ne fait pas partie de la version actuelle")]
    public async Task Pages_sans_contenu_affichees_avec_leur_message(string url, int statut, string message)
    {
        await using var u = new UsineBackOffice();
        var reponse = await u.Client(RolesApi.Guichetier).GetAsync(url);
        Assert.Equal(statut, (int)reponse.StatusCode);
        var html = System.Net.WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains(message, html);
        Assert.Contains("etat-carte", html);
    }
}
