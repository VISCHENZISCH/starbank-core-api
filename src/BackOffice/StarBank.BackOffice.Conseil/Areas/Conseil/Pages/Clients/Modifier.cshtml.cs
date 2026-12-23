using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Areas.Conseil.Pages.Clients;

/// <summary>
/// Modifier la fiche : téléphone, e-mail et adresse, avec un motif obligatoire et une case de confirmation,
/// puis POST protégé, redirection vers la fiche et notification (PRG). Les valeurs ne sont jamais journalisées.
/// </summary>
public class ModifierModel(IClientsApi api, ILogger<ModifierModel> journal) : PageModel
{
    [BindProperty] public string? Telephone { get; set; }
    [BindProperty] public string? Email { get; set; }
    [BindProperty] public string? Adresse { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VueModificationClient? Vue { get; private set; }
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }
    public string? MessageErreur { get; private set; }
    public string? ReferenceIncident { get; private set; }

    private Acteur Conseiller => new(User.EmployeId(), User.Login());

    public async Task<IActionResult> OnGetAsync(Guid id)
    {
        var fiche = await LireAsync(id);
        if (fiche.Introuvable) return NotFound();
        if (fiche.Fiche is { } f)
        {
            Vue = VueModificationClient.Depuis(f);
            Adresse = Vue.AdresseActuelle;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id)
    {
        var fiche = await LireAsync(id);
        if (fiche.Introuvable) return NotFound();
        if (fiche.Fiche is not { } f) return Page();
        Vue = VueModificationClient.Depuis(f);

        var v = VueModificationClient.Valider(new SaisieCoordonnees(Telephone, Email, Adresse, Motif), f.Coordonnees);
        foreach (var (champ, message) in v.Erreurs) ModelState.AddModelError(champ, message);
        ConfirmationManquante = !Confirme;
        if (v.Coordonnees is null || ConfirmationManquante) return Page();

        try
        {
            var resultat = await api.ModifierCoordonneesAsync(Conseiller, id, v.Coordonnees, v.Motif!, HttpContext.RequestAborted);
            if (resultat == ResultatAcces.Introuvable) return NotFound();
            if (resultat == ResultatAcces.Doublon)
            {
                ErreurAction = "Un autre client a déjà ce téléphone ou cet e-mail. Rien n'a été modifié : vérifiez la saisie.";
                return Page();
            }
            journal.LogInformation("Coordonnées du client {ClientId} modifiées par {Login} ({Champs}, {Resultat})",
                id, User.Login(), string.Join(",", v.Changes), resultat);
            TempData[Toast.Cle] = resultat == ResultatAcces.SansEffet
                ? "Aucun changement : les coordonnées étaient déjà à jour."
                : VueModificationClient.Toast(v.Changes);
            return Redirect(LiensConseil.FicheClient(id));
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Modification des coordonnées impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            ErreurAction = $"{VueFicheClient.MessageErreur(e)} Référence : {reference}.";
            return Page();
        }
    }

    private async Task<(bool Introuvable, FicheClient? Fiche)> LireAsync(Guid id)
    {
        try
        {
            var fiche = await api.LireFicheAsync(Conseiller, id, HttpContext.RequestAborted);
            return (fiche is null, fiche);
        }
        catch (ApiCoreException e)
        {
            ReferenceIncident = Format.ReferenceIncident();
            journal.LogError(e, "Modification de fiche : API Core indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, ReferenceIncident);
            MessageErreur = VueFicheClient.MessageErreur(e);
            return (false, null);
        }
    }
}
