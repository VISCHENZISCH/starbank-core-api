using Microsoft.EntityFrameworkCore;
using StarBank.Portail.Donnees;

namespace StarBank.Portail.Consultation;

public record CompteVue(Guid Id, string Numero, string Intitule, TypeCompte Type, decimal Solde, string Devise, bool Bloque, DateTime ArreteLe);

public record OperationVue(string Reference, string Libelle, TypeOperation Type, decimal Montant, DateTime Date);

public record PageOperations(CompteVue Compte, int Page, int Taille, int Total, IReadOnlyList<OperationVue> Operations);

/// <summary>Lecture de la copie des comptes. Chaque lecture est limitée au client de la session.</summary>
public class LecteurComptes(PortailDbContext db)
{
    public const int TaillePage = 20;

    public async Task<IReadOnlyList<CompteVue>> ListerAsync(Guid clientId, CancellationToken ct) =>
        await Comptes(clientId).OrderBy(c => c.Numero).Select(c =>
            new CompteVue(c.Id, c.Numero, c.Intitule, c.Type, c.Solde, c.Devise, c.Bloque, c.ArreteLe)).ToListAsync(ct);

    /// <summary>Null si le compte n'existe pas ou n'est pas à ce client : la réponse est la même.</summary>
    public async Task<PageOperations?> LireAsync(Guid clientId, Guid compteId, int page, CancellationToken ct)
    {
        var compte = await Comptes(clientId).Where(c => c.Id == compteId).Select(c =>
            new CompteVue(c.Id, c.Numero, c.Intitule, c.Type, c.Solde, c.Devise, c.Bloque, c.ArreteLe)).FirstOrDefaultAsync(ct);
        if (compte is null) return null;

        var operations = db.Operations.AsNoTracking().Where(o => o.CompteId == compteId);
        var total = await operations.CountAsync(ct);
        var lignes = await operations.OrderByDescending(o => o.Date).ThenBy(o => o.TransactionId)
            .Skip((page - 1) * TaillePage).Take(TaillePage)
            .Select(o => new OperationVue(o.Reference, o.Libelle, o.Type, o.Montant, o.Date)).ToListAsync(ct);
        return new(compte, page, TaillePage, total, lignes);
    }

    private IQueryable<CompteProjete> Comptes(Guid clientId) => db.Comptes.AsNoTracking().Where(c => c.ClientId == clientId);
}
