using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using StarBank.Application.Portail;

namespace StarBank.Application.Abstractions;

/// <summary>Base db-portail, vue par l'API (flux 5). Seul CoreSync s'en sert ; enregistrée seulement si l'espace client est relié.</summary>
public interface IPortailDbContext
{
    DbSet<ClientProjete> Clients { get; }
    DbSet<CompteProjete> Comptes { get; }
    DbSet<OperationProjetee> Operations { get; }
    DbSet<Releve> Releves { get; }
    DbSet<ConnexionClient> Connexions { get; }
    DbSet<OuvertureDeposee> Ouvertures { get; }

    ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
