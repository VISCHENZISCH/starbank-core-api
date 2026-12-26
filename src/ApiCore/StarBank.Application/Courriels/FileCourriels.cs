using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Employes;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Courriels;

/// <summary>
/// File d'attente des e-mails. Un service y ajoute un e-mail avant son propre enregistrement : l'opération et l'e-mail sont
/// enregistrés ensemble, ou pas du tout. L'envoi vient après ; un échec est réessayé et ne touche jamais l'opération.
/// </summary>
public partial class FileCourriels(
    IStarBankDbContext db, IEnvoiCourriel envoi, IEmpreinteCode empreintes, IOptions<BackOfficeOptions> backOffice,
    ILogger<FileCourriels> journal, TimeProvider horloge)
{
    public const string CauseRemplace = "Remplacé par une demande plus récente";
    public const string CauseSansObjet = "Compte, accès ou adresse modifié depuis la demande";
    public const string CauseInterrompu = "Dernier essai interrompu";

    private const int ParPassage = 20;

    private DateTime Maintenant() => horloge.GetUtcNow().UtcDateTime;

    /// <summary>Ajoute un e-mail pour un client au contexte ; l'appelant enregistre.</summary>
    public void Ajouter(TypeCourriel type, Guid clientId, string adresse) =>
        Ajouter(new CourrielAEnvoyer { Type = type, ClientId = clientId, Adresse = adresse.Trim() });

    /// <summary>Prévient un demandeur que sa demande d'ouverture est refusée ; l'appelant enregistre.</summary>
    public void AjouterRefusOuverture(string adresse) =>
        Ajouter(new CourrielAEnvoyer { Type = TypeCourriel.RefusOuverture, Adresse = adresse.Trim() });

    /// <summary>Ajoute un e-mail pour un employé au contexte ; l'appelant enregistre.</summary>
    public CourrielAEnvoyer AjouterPourEmploye(TypeCourriel type, Guid employeId, string adresse) =>
        Ajouter(new CourrielAEnvoyer { Type = type, EmployeId = employeId, Adresse = adresse.Trim() });

    private CourrielAEnvoyer Ajouter(CourrielAEnvoyer courriel)
    {
        courriel.CreeLe = courriel.ProchainEssaiLe = Maintenant();
        db.Courriels.Add(courriel);
        return courriel;
    }

    /// <summary>Envoie les e-mails dont l'heure est venue, du plus ancien au plus récent.</summary>
    public async Task EnvoyerEnAttenteAsync(CancellationToken ct)
    {
        var maintenant = Maintenant();
        var ids = await db.Courriels.AsNoTracking()
            .Where(c => c.Statut == StatutCourriel.EnAttente && c.ProchainEssaiLe <= maintenant)
            .OrderBy(c => c.CreeLe).Select(c => c.Id).Take(ParPassage).ToListAsync(ct);
        foreach (var id in ids)
        {
            db.ChangeTracker.Clear();
            try
            {
                await EnvoyerUnAsync(id, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Accès modifié ou e-mail pris ailleurs au même instant : rien n'est parti, la ligne reste en attente.
                EssaiReporte(id);
            }
        }
    }

    private async Task EnvoyerUnAsync(Guid id, CancellationToken ct)
    {
        var courriel = await db.Courriels.FirstAsync(c => c.Id == id, ct);
        if (courriel.Statut != StatutCourriel.EnAttente) return;
        if (courriel.DernierEssaiFait)
        {
            await AbandonnerAsync(courriel, CauseInterrompu, ct);
            Abandon(id, courriel.Type, courriel.Essais, CauseInterrompu);
            return;
        }

        var adresse = courriel.Adresse!;
        var (contenu, obstacle) = await ComposerAsync(courriel, ct);
        if (contenu is not var (sujet, message))
        {
            await AbandonnerAsync(courriel, obstacle!, ct);
            Inutile(id, courriel.Type, obstacle!);
            return;
        }

        // Essai et empreinte enregistrés avant l'envoi : un code ou un lien reçu est toujours connu de l'API.
        courriel.CommencerEssai(Maintenant());
        await db.SaveChangesAsync(ct);
        try
        {
            await envoi.EnvoyerAsync(adresse, sujet, message, ct);
            courriel.MarquerEnvoye(Maintenant());
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // Jamais e.Message : la réponse d'un serveur d'e-mails peut contenir l'adresse du destinataire.
            var cause = e is EnvoiCourrielException connue ? connue.Cause : e.GetType().Name;
            courriel.NoterEchec(cause, Maintenant());
            if (courriel.Statut == StatutCourriel.Abandonne) Abandon(courriel.Id, courriel.Type, courriel.Essais, cause);
            else Echec(courriel.Id, courriel.Type, courriel.Essais, CourrielAEnvoyer.EssaisMax, cause);
        }
        // Sans annulation : l'e-mail est parti, un arrêt de l'API ne doit pas le faire renvoyer.
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Compose l'e-mail. Un code ou un lien est tiré ici, à chaque essai ; seule son empreinte est gardée. Sans contenu,
    /// l'obstacle dit pourquoi : la situation a pu changer entre la demande et l'envoi.
    /// </summary>
    private async Task<((string Sujet, string Message)? Contenu, string? Obstacle)> ComposerAsync(CourrielAEnvoyer courriel, CancellationToken ct)
    {
        if (courriel.Type == TypeCourriel.AlerteChangementAdresse)
            return ((ModelesCourriel.SujetAlerteAdresse,
                courriel.EmployeId is null ? ModelesCourriel.MessageAlerteAdresse : ModelesCourriel.MessageAlerteAdresseEmploye), null);

        if (courriel.Type == TypeCourriel.RefusOuverture)
            return ((ModelesCourriel.SujetRefusOuverture, ModelesCourriel.MessageRefusOuverture), null);

        var plusRecent = await db.Courriels.AnyAsync(
            c => c.Type == courriel.Type && c.ClientId == courriel.ClientId && c.EmployeId == courriel.EmployeId
                 && c.Id != courriel.Id && c.CreeLe > courriel.CreeLe, ct);
        if (plusRecent) return (null, CauseRemplace);

        var contenu = courriel.Type == TypeCourriel.CodeActivation
            ? await ComposerCodeAsync(courriel, ct)
            : await ComposerLienAsync(courriel, ct);
        return (contenu, contenu is null ? CauseSansObjet : null);
    }

    private async Task<(string, string)?> ComposerCodeAsync(CourrielAEnvoyer courriel, CancellationToken ct)
    {
        var acces = await db.AccesEnLigne.Include(a => a.Client).FirstOrDefaultAsync(a => a.ClientId == courriel.ClientId, ct);
        if (acces is not { Etat: EtatAcces.Actif, Client.Actif: true } || !Texte.MemeCourriel(acces.Client.Email, courriel.Adresse)) return null;

        var code = Generateur.Chiffres(6);
        acces.PoserCode(empreintes.Calculer(acces.ClientId, code), Maintenant());
        return (ModelesCourriel.SujetCode,
            ModelesCourriel.MessageCode(acces.Client.NumeroClient, code, (int)AccesEnLigne.DureeCode.TotalHours));
    }

    private async Task<(string, string)?> ComposerLienAsync(CourrielAEnvoyer courriel, CancellationToken ct)
    {
        var employe = await db.Employes.FirstOrDefaultAsync(e => e.Id == courriel.EmployeId, ct);
        if (employe is not { Actif: true } || !Texte.MemeCourriel(employe.Email, courriel.Adresse)) return null;

        var jeton = LienMotDePasse.Tirer();
        employe.PoserLien(LienMotDePasse.Empreinte(jeton), Maintenant());
        return (ModelesCourriel.SujetLien,
            ModelesCourriel.MessageLien(backOffice.Value.LienMotDePasse(jeton), (int)Employe.DureeLien.TotalMinutes));
    }

    private async Task AbandonnerAsync(CourrielAEnvoyer courriel, string cause, CancellationToken ct)
    {
        courriel.Abandonner(cause, Maintenant());
        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-mail {Id} ({Type}) non envoyé, essai {Essai} sur {Maximum} : {Cause}. Nouvel essai prévu.")]
    private partial void Echec(Guid id, TypeCourriel type, int essai, int maximum, string cause);

    [LoggerMessage(Level = LogLevel.Error, Message = "E-mail {Id} ({Type}) abandonné après {Essais} essai(s) : {Cause}.")]
    private partial void Abandon(Guid id, TypeCourriel type, int essais, string cause);

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail {Id} ({Type}) non envoyé, devenu inutile : {Cause}.")]
    private partial void Inutile(Guid id, TypeCourriel type, string cause);

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail {Id} modifié au même instant : envoi reporté.")]
    private partial void EssaiReporte(Guid id);
}
