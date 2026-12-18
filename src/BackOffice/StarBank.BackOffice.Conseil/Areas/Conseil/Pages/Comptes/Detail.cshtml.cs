using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;
using StarBank.BackOffice.Conseil.Comptes;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Comptes;

/// <summary>Détail d'un compte du portefeuille. Un compte hors portefeuille donne 404, comme un compte inexistant.</summary>
public class DetailModel(IClientsApi api, TimeProvider horloge, ILogger<DetailModel> journal) : PageModel
{
    public const int NumeroMax = 20;

    public VueCompte? Vue { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    public async Task<IActionResult> OnGetAsync(string numero)
    {
        if (string.IsNullOrWhiteSpace(numero) || numero.Length > NumeroMax) return NotFound();
        try
        {
            var detail = await api.LireCompteAsync(new Acteur(User.EmployeId(), User.Login()), numero.Trim(), HttpContext.RequestAborted);
            if (detail is null) return NotFound();
            Vue = VueCompte.Depuis(detail, horloge.GetUtcNow());
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Compte indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = VueFicheClient.MessageErreur(e);
        }
        return Page();
    }
}
