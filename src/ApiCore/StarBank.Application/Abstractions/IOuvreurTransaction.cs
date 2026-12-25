using System.Data;
using Microsoft.EntityFrameworkCore.Storage;

namespace StarBank.Application.Abstractions;

/// <summary>Ouvre une transaction sur le contexte de la requête : tout ce qu'il enregistre ensuite réussit ou échoue d'un bloc.</summary>
public interface IOuvreurTransaction
{
    /// <summary>Null si la base ne connaît pas les transactions (base en mémoire des tests). Jeter sans valider annule tout.</summary>
    Task<IDbContextTransaction?> OuvrirAsync(IsolationLevel isolation, CancellationToken ct);
}
