using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using StarBank.BackOffice.Administration.ApiCore;
using StarBank.BackOffice.Administration.Supervision;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>
/// Répartition des clients entre les conseillers. ?de=… (identifiant ou « aucun ») ouvre la fenêtre de transfert : nouveau conseiller,
/// motif et confirmation, puis POST protégé et redirection. Le motif n'est jamais écrit dans le journal applicatif.
/// </summary>
public class PortefeuillesModel(IPortefeuillesApi api, ILogger<PortefeuillesModel> journal) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "de")] public string? De { get; set; }
    [BindProperty] public Guid? Vers { get; set; }
    [BindProperty] public string? Motif { get; set; }
    [BindProperty] public bool Confirme { get; set; }

    public VuePortefeuilles Vue { get; private set; } = null!;
    public LignePortefeuilleVue? Fenetre { get; private set; }
    public IReadOnlyList<DestinataireVue> Destinataires { get; private set; } = [];
    public bool ConfirmationManquante { get; private set; }
    public string? ErreurAction { get; private set; }

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostTransfererAsync()
    {
        Guid? de = Guid.TryParse(De, out var id) ? id : null;
        if (de is null && De != VuePortefeuilles.CodeAucun) return BadRequest();
        if (Vers is null) ModelState.AddModelError(nameof(Vers), "Choisissez le nouveau conseiller.");
        var motif = string.IsNullOrWhiteSpace(Motif) ? null : Motif.Trim().ReplaceLineEndings("\n");
        if (motif is null || motif.Length < VuePortefeuilles.MotifMin || motif.Length > VuePortefeuilles.MotifMax)
            ModelState.AddModelError(nameof(Motif), $"Le motif doit faire entre {VuePortefeuilles.MotifMin} et {VuePortefeuilles.MotifMax} caractères.");
        ConfirmationManquante = !Confirme;

        if (ModelState.IsValid && !ConfirmationManquante)
        {
            try
            {
                var r = await api.TransfererAsync(de, Vers!.Value, motif!, HttpContext.RequestAborted);
                if (r.Refus is null)
                {
                    journal.LogInformation("{Clients} client(s) passés de {De} à {Vers} par {Login}", r.Clients, de, Vers, User.Login());
                    TempData[Toast.Cle] = $"{VuePortefeuilles.Nombre(r.Clients)} {(r.Clients > 1 ? "donnés" : "donné")} · motif enregistré dans le journal d'audit";
                    return Redirect(VuePortefeuilles.UrlBase);
                }
                ErreurAction = r.Refus;
            }
            catch (ApiCoreException e)
            {
                var reference = Format.ReferenceIncident();
                journal.LogError(e, "Transfert de clients impossible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
                ErreurAction = $"Rien n'a été enregistré. Réessayez. Référence : {reference}.";
            }
        }

        await ChargerAsync();
        if (Fenetre is not null || Vue.EnErreur) return Page();
        TempData[Toast.Cle] = ErreurAction ?? "Aucun changement : ce portefeuille est vide.";
        return Redirect(VuePortefeuilles.UrlBase);
    }

    private async Task ChargerAsync()
    {
        try
        {
            Vue = VuePortefeuilles.Depuis(await api.LireAsync(HttpContext.RequestAborted));
            Fenetre = Vue.Lignes.FirstOrDefault(l => l.Code == De && l.HrefDonner is not null);
            if (Fenetre is not null) Destinataires = Vue.Destinataires(Fenetre.Code);
        }
        catch (ApiCoreException e)
        {
            var reference = Format.ReferenceIncident();
            journal.LogError(e, "Répartition des clients indisponible (statut {Statut}), incident {Reference}", e.CodeAffiche, reference);
            Vue = VuePortefeuilles.Erreur(e, reference);
        }
    }
}
