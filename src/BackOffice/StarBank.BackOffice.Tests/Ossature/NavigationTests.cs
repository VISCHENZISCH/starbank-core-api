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
    [InlineData("/Aide", "/Aide?sujet=comptes", true)]
    public void Lien_courant(string chemin, string url, bool attendu) =>
        Assert.Equal(attendu, ConstructeurMenu.EstCourant(chemin, url));

    [Fact]
    public void Temps_restant_de_la_session()
    {
        var maintenant = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.Zero);
        SessionMenu Dans(TimeSpan reste) => ConstructeurMenu.Session(maintenant + reste - TimeSpan.FromHours(8), maintenant + reste, maintenant);

        Assert.Equal(("Fin de session dans", "6 h 12", 77, false), Lire(Dans(new TimeSpan(6, 12, 0))));
        Assert.Equal(("Fin de session dans", "31 min", 6, false), Lire(Dans(new TimeSpan(0, 30, 30))));
        Assert.Equal(("Session bientôt fermée", "5 min", 0, true), Lire(Dans(new TimeSpan(0, 4, 30))));
        Assert.Equal(("Session", "Expirée", 0, true), Lire(Dans(TimeSpan.FromMinutes(-1))));
        Assert.Equal(("Session", "Ouverte", 100, false), Lire(ConstructeurMenu.Session(null, null, maintenant)));

        static (string, string, int, bool) Lire(SessionMenu s) => (s.Libelle, s.Reste, s.Pourcent, s.Bientot);
    }

    [Theory]
    [InlineData("Adjoa Hounkpè", "A. Hounkpè")]
    [InlineData("Koffi", "Koffi")]
    public void Nom_court(string nom, string court)
    {
        Assert.Equal(court, Revendications.NomCourt(nom));
    }

    [Fact]
    public void Pagination_comme_la_maquette()
    {
        var p = new Pagination(1, 8, 248, n => $"?page={n}");
        Assert.Equal(31, p.NombrePages);
        Assert.Equal(new int?[] { 1, 2, 3, 4, 5, null, 31 }, p.Numeros());
        Assert.Equal(new int?[] { 1, null, 14, 15, 16, null, 31 }, new Pagination(15, 8, 248, _ => "").Numeros());
        Assert.Equal(new int?[] { 1 }, new Pagination(1, 8, 0, _ => "").Numeros());
    }

    [Fact]
    public void La_pagination_montre_toujours_la_page_precedente_et_la_suivante()
    {
        for (var pages = 1; pages <= 40; pages++)
            for (var page = 1; page <= pages; page++)
            {
                var numeros = new Pagination(page, 1, pages, _ => "").Numeros();
                Assert.Contains(page, numeros);
                if (page > 1) Assert.Contains(page - 1, numeros);
                if (page < pages) Assert.Contains(page + 1, numeros);
                Assert.Equal(1, numeros[0]);
                Assert.Equal(pages, numeros[^1]);
                Assert.Equal(Math.Min(pages, 7), numeros.Count);
            }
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
