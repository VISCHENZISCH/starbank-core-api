using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>
/// « Vérifier un export » : le fichier téléversé (<see cref="IAdministrationApi.TailleMaxVerification"/> au plus) est envoyé tel quel à l'API Core, qui recalcule son empreinte
/// et la compare à celle enregistrée au journal lors de l'export. Le fichier n'est ni conservé ni journalisé.
/// </summary>
[RequestSizeLimit(IAdministrationApi.TailleMaxVerification + 1024 * 1024)]
public class VerifierExportModel(IAdministrationApi api, ILogger<VerifierExportModel> journal) : PageModel
{
    public VueVerificationExport? Resultat { get; private set; }
    public string? Erreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(IFormFile? fichier, CancellationToken ct)
    {
        if (fichier is null || fichier.Length == 0) return Refuser(VueVerificationExport.MessageFichierVide);
        if (fichier.Length > IAdministrationApi.TailleMaxVerification) return Refuser(VueVerificationExport.MessageFichierTropGros);

        byte[] contenu;
        await using (var flux = fichier.OpenReadStream())
        {
            contenu = new byte[fichier.Length];
            await flux.ReadExactlyAsync(contenu, ct);
        }

        try
        {
            var verification = await api.VerifierExportAsync(contenu, ct);
            Resultat = VueVerificationExport.Depuis(verification);
            journal.LogInformation("Vérification d'un export du journal par {Login} : {Issue} ({Entrees} entrées)",
                User.Login(), verification.Issue, verification.NombreEntrees);
        }
        catch (ApiCoreException e) when (e.EstRefusMetier && !string.IsNullOrWhiteSpace(e.Probleme?.Detail))
        {
            journal.LogWarning("Fichier d'export refusé par l'API Core pour {Login} : {Detail}", User.Login(), e.Probleme!.Detail);
            Erreur = e.Probleme.Detail;
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Vérification d'un export impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            Erreur = VueTableauDeBordAdmin.MessageErreurApi(e);
        }
        return Page();
    }

    private PageResult Refuser(string message)
    {
        Erreur = message;
        return Page();
    }
}
