using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Clients;

/// <summary>
/// Répartition des clients entre les conseillers. Un conseiller ne voit que son portefeuille : quand il part, ses clients
/// ne sont plus suivis tant qu'un administrateur ne les a pas donnés à un autre.
/// </summary>
public class PortefeuilleService(IStarBankDbContext db)
{
    public const string CodeMemeConseiller = "MemeConseiller";
    public const string CodeConseillerInvalide = "ConseillerInvalide";
    public const string CodeSansClient = "SansClient";

    public async Task<PortefeuillesDto> ListerAsync(CancellationToken ct) => new()
    {
        SansConseiller = await db.Clients.CountAsync(c => c.ConseillerId == null, ct),
        Elements = await db.Employes.AsNoTracking()
            .Where(e => (e.Role == Role.Conseiller && e.Actif) || e.ClientsConseilles.Any())
            .OrderBy(e => e.Nom).ThenBy(e => e.Matricule)
            .Select(e => new PortefeuilleDto
            {
                EmployeId = e.Id, Matricule = e.Matricule, Nom = e.Nom, Login = e.Login, Role = e.Role, Actif = e.Actif,
                Clients = e.ClientsConseilles.Count
            })
            .ToListAsync(ct)
    };

    /// <summary>Donne tous les clients de l'un à l'autre. Rend leur nombre et les deux identifiants de connexion, pour l'audit.</summary>
    public async Task<(int Clients, string De, string Vers)> TransfererAsync(Guid? deId, Guid versId, CancellationToken ct)
    {
        if (deId == versId)
            throw new DomainException("Choisissez deux conseillers différents.", CodeMemeConseiller);
        var de = deId is null ? "aucun"
            : await db.Employes.Where(e => e.Id == deId).Select(e => e.Login).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Employé", deId);
        var vers = await db.Employes.Where(e => e.Id == versId && e.Actif && e.Role == Role.Conseiller).Select(e => e.Login).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("Le nouveau conseiller doit être un conseiller actif.", CodeConseillerInvalide);

        var clients = await db.Clients.Where(c => c.ConseillerId == deId).ToListAsync(ct);
        if (clients.Count == 0)
            throw new DomainException("Aucun client à donner : ce portefeuille est vide.", CodeSansClient);
        foreach (var client in clients) client.ConseillerId = versId;
        await db.SaveChangesAsync(ct);
        return (clients.Count, de, vers);
    }
}
