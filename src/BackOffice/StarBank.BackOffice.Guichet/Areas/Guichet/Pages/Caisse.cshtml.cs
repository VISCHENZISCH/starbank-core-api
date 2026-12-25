using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Guichet.ApiCore;
using StarBank.BackOffice.Guichet.Operations;

namespace StarBank.BackOffice.Guichet.Areas.Guichet.Pages;

/// <summary>
/// Accueil du guichet : caisse du jour du guichetier connecté (statut, opérations saisies, entrées, sorties, en attente),
/// espèces attendues en caisse, recherche d'un compte et accès direct au dépôt et au retrait.
/// Ouverture (fonds d'ouverture de 0 à <see cref="ReglesGuichet.FondsMaximum"/>) et clôture (espèces comptées, écart par rapport
/// aux espèces attendues) de la caisse : aucune opération n'est possible tant que la caisse n'est pas ouverte, ni après sa clôture.
/// </summary>
public class CaisseModel(IGuichetApi api, TimeProvider horloge, ILogger<CaisseModel> journal) : PageModel
{
    public VueCaisse Vue { get; private set; } = null!;

    [BindProperty] public string? FondsOuverture { get; set; }
    [BindProperty] public string? EspecesComptees { get; set; }

    // Clôture tardive d'une caisse oubliée
    [BindProperty] public DateOnly? JourAncienne { get; set; }
    [BindProperty] public string? EspecesAncienne { get; set; }
    [BindProperty] public string? MotifAncienne { get; set; }

    /// <summary>Refus de l'API ou panne lors d'une ouverture ou d'une clôture, affiché au-dessus des formulaires.</summary>
    public string? ErreurAction { get; private set; }

    private Guichetier Guichetier => new(User.EmployeId(), User.Login());

    public Task<IActionResult> OnGetAsync() => ChargerAsync();

    public async Task<IActionResult> OnPostOuvrirAsync()
    {
        var (fonds, erreur) = VueCaisse.LireFonds(FondsOuverture);
        if (erreur is not null)
        {
            ModelState.AddModelError(nameof(FondsOuverture), erreur);
            return await ChargerAsync();
        }
        try
        {
            var r = await api.OuvrirCaisseAsync(Guichetier, fonds!.Value, HttpContext.RequestAborted);
            if (r.Refusee)
            {
                ErreurAction = r.Refus;
                return await ChargerAsync();
            }
            journal.LogInformation("Caisse ouverte par {Login} avec un fonds de {Fonds} F", User.Login(), fonds);
            TempData[Toast.Cle] = VueCaisse.MessageOuverture(r.Caisse!);
            return Redirect(LiensGuichet.Caisse);
        }
        catch (ApiCoreException e)
        {
            ErreurAction = Incident(e, "Ouverture de la caisse impossible");
            return await ChargerAsync();
        }
    }

    public async Task<IActionResult> OnPostCloturerAsync()
    {
        var (comptees, erreur) = VueCaisse.LireEspecesComptees(EspecesComptees);
        if (erreur is not null)
        {
            ModelState.AddModelError(nameof(EspecesComptees), erreur);
            return await ChargerAsync();
        }
        try
        {
            var r = await api.CloturerCaisseAsync(Guichetier, comptees!.Value, HttpContext.RequestAborted);
            if (r.Refusee)
            {
                ErreurAction = r.Refus;
                return await ChargerAsync();
            }
            var attendues = VueCaisse.Depuis(r.Caisse!, horloge.GetUtcNow(), null).EspecesAttenduesMontant;
            journal.LogInformation("Caisse clôturée par {Login} : {Comptees} F comptés pour {Attendues} F attendus", User.Login(), comptees, attendues);
            TempData[Toast.Cle] = VueCaisse.MessageCloture(comptees.Value, attendues);
            return Redirect(LiensGuichet.Caisse);
        }
        catch (ApiCoreException e)
        {
            ErreurAction = Incident(e, "Clôture de la caisse impossible");
            return await ChargerAsync();
        }
    }

    public async Task<IActionResult> OnPostCloturerAncienneAsync()
    {
        var (comptees, erreurEspeces) = VueCaisse.LireEspecesComptees(EspecesAncienne);
        var (motif, erreurMotif) = VueCaisse.LireMotif(MotifAncienne);
        if (erreurEspeces is not null) ModelState.AddModelError(nameof(EspecesAncienne), erreurEspeces);
        if (erreurMotif is not null) ModelState.AddModelError(nameof(MotifAncienne), erreurMotif);
        if (JourAncienne is not { } jour || comptees is null || motif is null) return await ChargerAsync();
        try
        {
            var r = await api.CloturerAncienneCaisseAsync(Guichetier, jour, comptees.Value, motif, HttpContext.RequestAborted);
            if (r.Refusee)
            {
                ErreurAction = r.Refus;
                return await ChargerAsync();
            }
            var attendues = VueCaisse.Depuis(r.Caisse!, horloge.GetUtcNow(), null).EspecesAttenduesMontant;
            journal.LogInformation("Caisse du {Jour} clôturée en retard par {Login} : {Comptees} F comptés pour {Attendues} F attendus", jour, User.Login(), comptees, attendues);
            TempData[Toast.Cle] = VueCaisse.MessageCloture(comptees.Value, attendues);
            return Redirect(LiensGuichet.Caisse);
        }
        catch (ApiCoreException e)
        {
            ErreurAction = Incident(e, "Clôture tardive de la caisse impossible");
            return await ChargerAsync();
        }
    }

    private string Incident(ApiCoreException e, string message)
    {
        var reference = Format.ReferenceIncident();
        journal.LogError(e, "{Message} (statut {Statut}), incident {Reference}", message, e.CodeAffiche, reference);
        return e.EstRefusMetier && e.Probleme?.Detail is { Length: > 0 } detail
            ? detail
            : $"{VueCaisse.MessageErreurApi(e)} Référence : {reference}.";
    }

    private async Task<IActionResult> ChargerAsync()
    {
        var maintenant = horloge.GetUtcNow();
        try
        {
            var caisse = await api.LireCaisseAsync(Guichetier, HttpContext.RequestAborted);
            var ancienne = caisse.AncienneOuverte is { } jour ? await api.LireAncienneCaisseAsync(Guichetier, jour, HttpContext.RequestAborted) : null;
            Vue = VueCaisse.Depuis(caisse, maintenant, null, ancienne);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Caisse du jour indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VueCaisse.Erreur(e, reference, DateOnly.FromDateTime(Format.EnAgence(maintenant).DateTime), null);
        }
        return Page();
    }
}
