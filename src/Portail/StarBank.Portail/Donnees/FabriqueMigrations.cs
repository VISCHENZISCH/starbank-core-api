using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StarBank.Portail.Donnees;

/// <summary>
/// Utilisée par les seuls outils de migration (dotnet ef, conteneur svc-portail-migrations), jamais par le portail. La connexion
/// est celle du rôle propriétaire des tables, dans ConnectionStrings__Portail ; créer une migration n'en demande aucune.
/// </summary>
public class FabriqueMigrations : IDesignTimeDbContextFactory<PortailDbContext>
{
    public PortailDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<PortailDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Portail") is { Length: > 0 } c ? c : "Host=inutilise").Options);
}
