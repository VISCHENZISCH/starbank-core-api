using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Transactions;
using StarBank.Domain.Entities;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Comptes;

public class CompteService(IStarBankDbContext db)
{
    public async Task<CompteDto> ObtenirAsync(Guid id, CancellationToken ct) =>
        CompteDto.From(await db.Comptes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Compte", id));

    public async Task<CompteDto> OuvrirAsync(OuvrirCompteRequest req, CancellationToken ct)
    {
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == req.ClientId, ct)
            ?? throw new NotFoundException("Client", req.ClientId);
        if (!client.Actif)
            throw new DomainException("Impossible d'ouvrir un compte pour un client inactif.");

        var compte = new Compte
        {
            NumeroCompte = Generateur.NumeroCompte(),
            Type = req.Type,
            Devise = req.Devise,
            ClientId = client.Id
        };
        db.Comptes.Add(compte);
        await db.SaveChangesAsync(ct);
        return CompteDto.From(compte);
    }

    public Task<CompteDto> BloquerAsync(Guid id, CancellationToken ct) => DefinirBlocageAsync(id, true, ct);
    public Task<CompteDto> DebloquerAsync(Guid id, CancellationToken ct) => DefinirBlocageAsync(id, false, ct);

    private async Task<CompteDto> DefinirBlocageAsync(Guid id, bool bloque, CancellationToken ct)
    {
        var compte = await db.Comptes.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Compte", id);
        compte.Bloque = bloque;
        await db.SaveChangesAsync(ct);
        return CompteDto.From(compte);
    }

    public async Task<TransactionListeDto> ListerTransactionsAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Comptes.AnyAsync(c => c.Id == id, ct))
            throw new NotFoundException("Compte", id);

        var transactions = await db.Transactions.AsNoTracking()
            .Where(t => t.CompteSourceId == id || t.CompteDestinationId == id)
            .OrderByDescending(t => t.DateOperation)
            .ToListAsync(ct);
        return new TransactionListeDto { Elements = transactions.Select(TransactionDto.From).ToList() };
    }
}
