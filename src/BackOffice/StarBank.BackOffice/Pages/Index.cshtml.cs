using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Caching.Memory;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.TableauDeBord;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Navigation;
using StarBank.BackOffice.TableauDeBord;

namespace StarBank.BackOffice.Pages;

/// <summary>
/// Tableau de bord. Il n'existe que pour le conseiller (maquette Tableau-de-bord) :
/// les autres rôles sont redirigés vers la page d'accueil de leur premier module.
/// Les choix de période et d'échelle et « Actualiser » passent par htmx (en-tête HX-Request) :
/// seule la zone du tableau est renvoyée. Sans JavaScript, les mêmes formulaires GET rechargent la page.
/// </summary>
public class IndexModel(
    ConstructeurMenu menu,
    IAuthorizationService autorisation,
    ITableauDeBordApi api,
    IMemoryCache cache,
    TimeProvider horloge,
    ILogger<IndexModel> journal) : PageModel
{
    public const string VuePartielle = "_TableauDeBord";

    [BindProperty(SupportsGet = true, Name = "periode")]
    public string? Periode { get; set; }

    [BindProperty(SupportsGet = true, Name = "echelle")]
    public string? Echelle { get; set; }

    public VueTableauDeBord Vue { get; private set; } = null!;

    /// <summary>Même zone à l'état « chargement », affichée par la CSS pendant une requête htmx.</summary>
    public VueTableauDeBord Squelette { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        if (!(await autorisation.AuthorizeAsync(User, NomsPolicies.Conseiller)).Succeeded)
        {
            var premier = (await menu.ModulesAccessiblesAsync(HttpContext)).FirstOrDefault();
            return premier is null ? RedirectToPage("/AccesRefuse") : LocalRedirect(premier.UrlAccueil);
        }

        var periode = FormatTableau.LirePeriode(Periode);
        var echelle = FormatTableau.LireEchelle(Echelle);
        var proprietaire = "Portefeuille · " + Revendications.NomCourt(User.NomAffiche());
        var cle = $"tdb:derniere-reussite:{User.EmployeId()}";

        try
        {
            var donnees = await api.LireAsync(User.EmployeId(), periode, echelle, HttpContext.RequestAborted);
            cache.Set(cle, donnees.AuDate, TimeSpan.FromHours(8));
            Vue = VueTableauDeBord.Donnees(donnees, periode, echelle, proprietaire);
        }
        catch (ApiCoreException e)
        {
            var reference = ReferenceIncident();
            journal.LogError(e, "Tableau de bord indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueTableauDeBord.Erreur(e, reference, cache.TryGetValue(cle, out DateTimeOffset r) ? r : null,
                horloge.GetUtcNow(), periode, echelle, proprietaire);
        }

        // La réponse dépend de l'en-tête htmx : un cache ne doit jamais servir le fragment à la place de la page.
        Response.Headers.Vary = "HX-Request";
        if (EstFragmentHtmx(Request))
            return Partial(VuePartielle, Vue);

        Squelette = VueTableauDeBord.Chargement(periode, echelle, proprietaire);
        return Page();
    }

    /// <summary>Requête htmx ordinaire ; une restauration d'historique veut la page entière.</summary>
    public static bool EstFragmentHtmx(HttpRequest requete) =>
        requete.Headers["HX-Request"] == "true" && requete.Headers["HX-History-Restore-Request"] != "true";

    /// <summary>« INC-7F3A-21 » : référence courte, communiquée au support et écrite dans le journal.</summary>
    public static string ReferenceIncident() =>
        $"INC-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2))}-{RandomNumberGenerator.GetInt32(10, 100)}";
}
