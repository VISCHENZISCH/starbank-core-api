using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using StarBank.Application.Abstractions;

namespace StarBank.Infrastructure.Persistence;

public sealed class OuvreurTransaction(StarBankDbContext db) : IOuvreurTransaction
{
    public async Task<IDbContextTransaction?> OuvrirAsync(IsolationLevel isolation, CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(isolation, ct) : null;
}
