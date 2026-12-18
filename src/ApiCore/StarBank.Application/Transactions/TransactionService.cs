using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Transactions;

/// <summary>
/// Cycle de vie : création (EnAttente, aucun mouvement de fonds) → validation (mouvements appliqués)
/// ou rejet (motif obligatoire).
/// </summary>
public class TransactionService(IStarBankDbContext db)
{
    public async Task<TransactionDto> ObtenirAsync(Guid id, CancellationToken ct) =>
        TransactionDto.From(await db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException("Transaction", id));

    public async Task<TransactionDto> CreerAsync(NouvelleTransactionRequest req, Guid employeId, CancellationToken ct)
    {

        var source = await db.Comptes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == req.CompteSourceId, ct)
            ?? throw new NotFoundException("Compte", req.CompteSourceId);

        if (req.Type == TypeTransaction.Virement)
        {
            if (req.CompteDestinationId is not { } destId)
                throw new DomainException("Un virement exige un compte destination.");
            if (destId == source.Id)
                throw new DomainException("Le compte destination doit être différent du compte source.");
            var destination = await db.Comptes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == destId, ct)
                ?? throw new NotFoundException("Compte", destId);
            if (destination.Devise != source.Devise)
                throw new DomainException("Virement entre devises différentes non pris en charge.");
        }
        else if (req.CompteDestinationId is not null)
        {
            throw new DomainException($"Une opération de type {req.Type} n'a pas de compte destination.");
        }

        var transaction = new Transaction
        {
            Reference = Generateur.ReferenceTransaction(),
            Type = req.Type,
            Montant = req.Montant,
            Libelle = req.Libelle,
            CompteSourceId = source.Id,
            CompteDestinationId = req.CompteDestinationId,
            EmployeId = employeId
        };
        db.Transactions.Add(transaction);
        await db.SaveChangesAsync(ct);
        return TransactionDto.From(transaction);
    }

    public async Task<TransactionDto> ValiderAsync(Guid id, Guid validateurId, CancellationToken ct)
    {
        var transaction = await db.Transactions
            .Include(t => t.CompteSource)
            .Include(t => t.CompteDestination)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException("Transaction", id);

        // Principe des quatre yeux : celui qui saisit une opération ne peut pas la valider.
        if (transaction.EmployeId == validateurId)
            throw new DomainException("Vous ne pouvez pas valider une opération que vous avez saisie.");

        // Valider() en premier : refuse une transaction déjà traitée avant tout mouvement.
        transaction.Valider();

        var source = transaction.CompteSource!;
        switch (transaction.Type)
        {
            case TypeTransaction.Depot:
                source.Crediter(transaction.Montant);
                break;
            case TypeTransaction.Retrait:
                source.Debiter(transaction.Montant);
                break;
            case TypeTransaction.Virement:
                source.Debiter(transaction.Montant);
                transaction.CompteDestination!.Crediter(transaction.Montant);
                break;
        }

        // Si une règle échoue plus haut, rien n'est enregistré : la transaction reste EnAttente.
        // Un conflit de concurrence sur un solde (xmin) remonte en DbUpdateConcurrencyException.
        await db.SaveChangesAsync(ct);
        return TransactionDto.From(transaction);
    }

    public async Task<TransactionDto> RejeterAsync(Guid id, RejeterTransactionRequest req, CancellationToken ct)
    {
        var transaction = await db.Transactions.FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException("Transaction", id);
        transaction.Rejeter(req.Motif);
        await db.SaveChangesAsync(ct);
        return TransactionDto.From(transaction);
    }
}
