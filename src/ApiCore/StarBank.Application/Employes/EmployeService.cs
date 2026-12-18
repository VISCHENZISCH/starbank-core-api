using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Employes;

/// <summary>
/// Règles de gestion des comptes employés :
/// seul un administrateur crée, modifie ou promeut un administrateur ;
/// personne n'agit sur son propre compte (rôle, désactivation, réinitialisation) ;
/// le dernier administrateur actif ne peut être ni désactivé ni rétrogradé.
/// </summary>
public class EmployeService(IStarBankDbContext db, IMotDePasseHasher hasher)
{
    public async Task<EmployeListeDto> ListerAsync(CancellationToken ct) => new()
    {
        Elements = (await db.Employes.AsNoTracking().OrderBy(e => e.Matricule).ToListAsync(ct))
            .Select(EmployeDto.From).ToList()
    };

    public async Task<EmployeDto> ObtenirAsync(Guid id, CancellationToken ct) =>
        EmployeDto.From(await db.Employes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException("Employé", id));

    public async Task<EmployeDto> CreerAsync(NouvelEmployeRequest req, Guid acteurId, CancellationToken ct)
    {
        var acteur = await ChargerAsync(acteurId, ct);
        if (req.Role == Role.Administrateur && acteur.Role != Role.Administrateur)
            throw new AccesRefuseException("Seul un administrateur peut créer un administrateur.");

        if (await db.Employes.AnyAsync(e => e.Matricule == req.Matricule || e.Login == req.Login, ct))
            throw new DomainException("Un employé avec ce matricule ou ce login existe déjà.");

        var employe = new Employe
        {
            Matricule = req.Matricule,
            Nom = req.Nom,
            Login = req.Login,
            MotDePasseHash = hasher.Hasher(req.MotDePasse),
            Role = req.Role,
            DoitChangerMotDePasse = true // mot de passe choisi par la RH/l'admin : provisoire
        };
        db.Employes.Add(employe);
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(employe);
    }

    public async Task<EmployeDto> DesactiverAsync(Guid id, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "désactiver", ct);
        await VerifierPasDernierAdministrateurAsync(cible, ct);
        cible.Actif = false;
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

    public async Task<EmployeDto> ReactiverAsync(Guid id, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "réactiver", ct);
        cible.Actif = true;
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

    public async Task<EmployeDto> ChangerRoleAsync(Guid id, ChangerRoleRequest req, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "changer le rôle de", ct);
        var acteur = await ChargerAsync(acteurId, ct);
        if (req.Role == Role.Administrateur && acteur.Role != Role.Administrateur)
            throw new AccesRefuseException("Seul un administrateur peut attribuer le rôle Administrateur.");
        if (cible.Role == Role.Administrateur && req.Role != Role.Administrateur)
            await VerifierPasDernierAdministrateurAsync(cible, ct);

        cible.Role = req.Role;
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

    public async Task<EmployeDto> ReinitialiserMotDePasseAsync(
        Guid id, ReinitialiserMotDePasseRequest req, Guid acteurId, CancellationToken ct)
    {
        var cible = await ChargerCibleAsync(id, acteurId, "réinitialiser le mot de passe de", ct);
        cible.MotDePasseHash = hasher.Hasher(req.NouveauMotDePasse);
        cible.DoitChangerMotDePasse = true; // mot de passe connu de la RH/l'admin : provisoire
        await db.SaveChangesAsync(ct);
        return EmployeDto.From(cible);
    }

    private async Task<Employe> ChargerAsync(Guid id, CancellationToken ct) =>
        await db.Employes.FirstOrDefaultAsync(e => e.Id == id, ct)
        ?? throw new NotFoundException("Employé", id);

    private async Task<Employe> ChargerCibleAsync(Guid id, Guid acteurId, string action, CancellationToken ct)
    {
        if (id == acteurId)
            throw new DomainException($"Vous ne pouvez pas {action} votre propre compte.");

        var cible = await ChargerAsync(id, ct);
        var acteur = await ChargerAsync(acteurId, ct);
        if (cible.Role == Role.Administrateur && acteur.Role != Role.Administrateur)
            throw new AccesRefuseException("Seul un administrateur peut agir sur le compte d'un administrateur.");
        return cible;
    }

    private async Task VerifierPasDernierAdministrateurAsync(Employe cible, CancellationToken ct)
    {
        if (cible.Role != Role.Administrateur || !cible.Actif) return;
        var autreAdmin = await db.Employes.AnyAsync(
            e => e.Id != cible.Id && e.Role == Role.Administrateur && e.Actif, ct);
        if (!autreAdmin)
            throw new DomainException("Opération impossible : c'est le dernier administrateur actif.");
    }
}
