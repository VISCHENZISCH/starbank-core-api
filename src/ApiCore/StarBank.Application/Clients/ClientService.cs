using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Clients;
    
public class ClientService(IStarBankDbContext db)
{
    public async Task<ClientListeDto> ListerAsync(CancellationToken ct) => new()
    {
        Elements = (await db.Clients.AsNoTracking().OrderBy(c => c.Nom).ThenBy(c => c.Prenom).ToListAsync(ct))
            .Select(c => ClientDto.From(c)).ToList()
    };

    public async Task<ClientDto> ObtenirAsync(Guid id, CancellationToken ct)
    {
        var client = await db.Clients.AsNoTracking().Include(c => c.Comptes)
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Client", id);
        return ClientDto.From(client, avecComptes: true);
    }

    public async Task<ClientDto> CreerAsync(NouveauClientRequest req, CancellationToken ct)
    {
        await VerifierConseillerAsync(req.ConseillerId, ct);

        var client = new Client
        {
            NumeroClient = Generateur.NumeroClient(),
            Nom = req.Nom,
            Prenom = req.Prenom,
            Email = req.Email ?? string.Empty,
            Telephone = req.Telephone ?? string.Empty,
            ConseillerId = req.ConseillerId
        };
        client.Comptes.Add(new Compte
        {
            NumeroCompte = Generateur.NumeroCompte(),
            Type = req.TypeComptePrincipal,
            Devise = req.Devise
        });

        db.Clients.Add(client);
        await db.SaveChangesAsync(ct);
        return ClientDto.From(client, avecComptes: true);
    }

    public async Task<ClientDto> ModifierAsync(Guid id, ModifierClientRequest req, CancellationToken ct)
    {
        var client = await db.Clients.Include(c => c.Comptes).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Client", id);
        await VerifierConseillerAsync(req.ConseillerId, ct);

        client.Nom = req.Nom;
        client.Prenom = req.Prenom;
        client.Email = req.Email ?? string.Empty;
        client.Telephone = req.Telephone ?? string.Empty;
        client.ConseillerId = req.ConseillerId;
        client.Actif = req.Actif;

        await db.SaveChangesAsync(ct);
        return ClientDto.From(client, avecComptes: true);
    }

    private async Task VerifierConseillerAsync(Guid? conseillerId, CancellationToken ct)
    {
        if (conseillerId is null) return;
        var ok = await db.Employes.AnyAsync(
            e => e.Id == conseillerId && e.Actif && e.Role == Role.Conseiller, ct);
        if (!ok)
            throw new DomainException($"L'employé '{conseillerId}' n'est pas un conseiller actif.");
    }
}
