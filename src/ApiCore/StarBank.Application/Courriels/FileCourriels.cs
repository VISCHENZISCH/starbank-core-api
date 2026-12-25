using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Courriels;

/// <summary>
/// File d'attente des e-mails. Un service y ajoute un e-mail avant son propre enregistrement : l'opération et l'e-mail sont
/// enregistrés ensemble, ou pas du tout. L'envoi vient après ; un échec est réessayé et ne touche jamais l'opération.
/// </summary>
public partial class FileCourriels(
    IStarBankDbContext db, IEnvoiCourriel envoi, IEmpreintePiece empreintes, ILogger<FileCourriels> journal, TimeProvider horloge)
{
    public const string CauseRemplace = "Remplacé par un code plus récent";
    public const string CauseSansObjet = "Accès, client ou adresse modifié depuis la demande";
    public const string CauseInterrompu = "Dernier essai interrompu";

    private const int ParPassage = 20;

    private DateTime Maintenant() => horloge.GetUtcNow().UtcDateTime;

    /// <summary>Ajoute l'e-mail au contexte ; l'appelant enregistre.</summary>
    public void Ajouter(TypeCourriel type, Guid clientId, string adresse)
    {
        var maintenant = Maintenant();
        db.Courriels.Add(new CourrielAEnvoyer
        {
            Type = type, ClientId = clientId, Adresse = adresse.Trim(), CreeLe = maintenant, ProchainEssaiLe = maintenant
        });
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
        string sujet, message;
        if (courriel.Type == TypeCourriel.CodeActivation)
        {
            var (code, obstacle) = await TirerCodeAsync(courriel, ct);
            if (code is null)
            {
                await AbandonnerAsync(courriel, obstacle!, ct);
                Inutile(id, courriel.Type, obstacle!);
                return;
            }
            (sujet, message) = (ModelesCourriel.SujetCode, ModelesCourriel.MessageCode(code));
        }
        else
        {
            (sujet, message) = (ModelesCourriel.SujetAlerteAdresse, ModelesCourriel.MessageAlerteAdresse);
        }

        // Essai et empreinte du code enregistrés avant l'envoi : un code reçu par le client est toujours connu de l'API.
        courriel.CommencerEssai(Maintenant());
        await db.SaveChangesAsync(ct);
        try
        {
            await envoi.EnvoyerAsync(adresse, sujet, message, ct);
            courriel.MarquerEnvoye(Maintenant());
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // Jamais e.Message : la réponse d'un serveur d'e-mails peut contenir l'adresse du client.
            var cause = e is EnvoiCourrielException connue ? connue.Cause : e.GetType().Name;
            courriel.NoterEchec(cause, Maintenant());
            if (courriel.Statut == StatutCourriel.Abandonne) Abandon(courriel.Id, courriel.Type, courriel.Essais, cause);
            else Echec(courriel.Id, courriel.Type, courriel.Essais, CourrielAEnvoyer.EssaisMax, cause);
        }
        // Sans annulation : l'e-mail est parti, un arrêt de l'API ne doit pas le faire renvoyer.
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Tire un code à 6 chiffres et n'en garde que l'empreinte ; chaque essai tire un nouveau code. Sans code, l'obstacle dit
    /// pourquoi : l'accès a pu être gelé, ou l'adresse changée, entre la demande et l'envoi.
    /// </summary>
    private async Task<(string? Code, string? Obstacle)> TirerCodeAsync(CourrielAEnvoyer courriel, CancellationToken ct)
    {
        var plusRecent = await db.Courriels.AnyAsync(
            c => c.ClientId == courriel.ClientId && c.Type == courriel.Type && c.Id != courriel.Id && c.CreeLe > courriel.CreeLe, ct);
        if (plusRecent) return (null, CauseRemplace);

        var acces = await db.AccesEnLigne.Include(a => a.Client).FirstOrDefaultAsync(a => a.ClientId == courriel.ClientId, ct);
        if (acces is not { Etat: EtatAcces.Actif, Client.Actif: true }
            || !string.Equals(acces.Client.Email.Trim(), courriel.Adresse, StringComparison.OrdinalIgnoreCase))
            return (null, CauseSansObjet);

        var code = Generateur.Chiffres(6);
        acces.CodeEmpreinte = empreintes.Calculer($"ACCES:{courriel.ClientId:N}:{code}");
        acces.CodeEnvoyeLe = Maintenant();
        return (code, null);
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
