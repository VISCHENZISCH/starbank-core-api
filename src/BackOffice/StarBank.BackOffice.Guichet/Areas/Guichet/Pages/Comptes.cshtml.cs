using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Guichet.Operations;

namespace StarBank.BackOffice.Guichet.Areas.Guichet.Pages;

/// <summary>Recherche d'un compte (numéro ou titulaire), avec dépôt et retrait en un clic. Le texte recherché n'est jamais journalisé.</summary>
public class ComptesModel(IGuichetApi api, ILogger<ComptesModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    public VueComptesGuichet Vue { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        var texte = VueComptesGuichet.NettoyerRecherche(Q);
        try
        {
            var comptes = await api.RechercherComptesAsync(new Guichetier(User.EmployeId(), User.Login()), texte, HttpContext.RequestAborted);
            Vue = VueComptesGuichet.Depuis(comptes, texte);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Recherche de comptes au guichet indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueComptesGuichet.Erreur(e, reference, texte);
        }
        return Page();
    }
}
