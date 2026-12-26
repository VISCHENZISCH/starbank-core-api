using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Courriels;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Ouvertures;

/// <summary>
/// Demandes d'ouverture de compte venues du site. Le demandeur n'est encore le client de personne : tous les conseillers voient
/// la même file, et le premier qui traite une demande l'emporte. L'acceptation se fait en créant le client
/// (<see cref="Clients.ClientService.CreerAsync"/>).
/// </summary>
public class OuvertureService(IStarBankDbContext db, FileCourriels courriels, TimeProvider horloge)
{
    public const int ListeMax = 200;

    private IQueryable<DemandeOuverture> EnAttente() =>
        db.DemandesOuverture.AsNoTracking().Where(d => d.Statut == StatutOuverture.EnAttente);

    /// <summary>Les plus anciennes d'abord.</summary>
    public async Task<DemandesOuvertureDto> ListerAsync(CancellationToken ct) => new()
    {
        Total = await CompterAsync(ct),
        Demandes = (await EnAttente().OrderBy(d => d.RecueLe).ThenBy(d => d.Id).Take(ListeMax).ToListAsync(ct))
            .Select(DemandeOuvertureDto.From).ToList()
    };

    public Task<int> CompterAsync(CancellationToken ct) => EnAttente().CountAsync(ct);

    /// <summary>Une demande en attente ; introuvable une fois traitée, ses données étant alors effacées.</summary>
    public async Task<DemandeOuvertureDto> LireAsync(Guid id, CancellationToken ct) =>
        DemandeOuvertureDto.From(await EnAttente().FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw new NotFoundException("Demande d'ouverture", id));

    /// <summary>Refuse la demande et prévient le demandeur par e-mail, sans lui donner le motif. Rend la référence, pour l'audit.</summary>
    public async Task<string> RefuserAsync(Guid id, string motif, Guid employeId, CancellationToken ct)
    {
        var demande = await ChargerAsync(db, id, ct);
        courriels.AjouterRefusOuverture(demande.Email);
        demande.Refuser(employeId, horloge.GetUtcNow().UtcDateTime, motif);
        await db.SaveChangesAsync(ct); // Statut est le jeton de concurrence : deux conseillers en même temps, le second reçoit 409
        return demande.Reference;
    }

    /// <summary>Demande à traiter : 404 si elle n'existe pas, 409 DemandeDejaTraitee si un autre conseiller l'a déjà traitée.</summary>
    internal static async Task<DemandeOuverture> ChargerAsync(IStarBankDbContext db, Guid id, CancellationToken ct)
    {
        var demande = await db.DemandesOuverture.FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw new NotFoundException("Demande d'ouverture", id);
        if (demande.Statut != StatutOuverture.EnAttente)
            throw new ConflitMetierException(DemandeOuverture.CodeDejaTraitee, "Cette demande d'ouverture a déjà été traitée.");
        return demande;
    }
}
