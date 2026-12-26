using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace StarBank.Portail.Donnees;

/// <summary>
/// /health lit la base : un mot de passe faux, des droits manquants ou une base arrêtée ne doivent pas répondre « Healthy ».
/// </summary>
public class SanteBase(PortailDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await db.Clients.AsNoTracking().AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
