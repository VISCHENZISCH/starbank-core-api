using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Sessions;

/// <summary>
/// Sessions des employés : une ligne par jeton d'accès émis (revendication sid). Le jeton n'est valable que tant que
/// sa session est ouverte et non expirée.
/// </summary>
public class SessionService(IStarBankDbContext db, TimeProvider horloge)
{
    /// <summary>La dernière activité n'est écrite qu'une fois par intervalle : pas une écriture par requête.</summary>
    public static readonly TimeSpan IntervalleActivite = TimeSpan.FromMinutes(1);

    private const string FournisseurMemoire = "Microsoft.EntityFrameworkCore.InMemory";

    public const string CodeSessionFermee = "SessionFermee";
    public const string CodeSessionCourante = "SessionCourante";

    /// <summary>
    /// Contrôle d'une requête authentifiée : la session doit exister pour cet employé, ne pas être fermée ni expirée.
    /// Met la dernière activité à jour (au plus une fois par minute).
    /// </summary>
    public async Task<bool> ValiderEtTracerAsync(Guid sessionId, Guid employeId, CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var session = await db.Sessions.AsNoTracking()
            .Where(s => s.Id == sessionId && s.EmployeId == employeId)
            .Select(s => new { s.FermeeLe, s.ExpireLe, s.DerniereActivite })
            .FirstOrDefaultAsync(ct);
        if (session is null || session.FermeeLe is not null || session.ExpireLe <= maintenant)
            return false;

        if (maintenant - session.DerniereActivite < IntervalleActivite)
            return true;

        var seuil = maintenant - IntervalleActivite;
        if (db.Database.ProviderName != FournisseurMemoire)
        {
            // Sans charger l'entité : deux requêtes simultanées ne se gênent pas (la seconde ne trouve plus rien à mettre à jour).
            await db.Sessions
                .Where(s => s.Id == sessionId && s.DerniereActivite <= seuil)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.DerniereActivite, maintenant), ct);
        }
        else
        {
            // Repli pour les fournisseurs sans ExecuteUpdate (base en mémoire des tests).
            var entite = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId, ct);
            if (entite is not null && entite.DerniereActivite <= seuil)
            {
                entite.DerniereActivite = maintenant;
                await db.SaveChangesAsync(ct);
            }
        }
        return true;
    }

    /// <summary>Sessions non fermées et non expirées, les plus récemment actives d'abord.</summary>
    public async Task<SessionListeDto> ListerOuvertesAsync(Guid? sessionCouranteId, CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => s.FermeeLe == null && s.ExpireLe > maintenant)
            .OrderByDescending(s => s.DerniereActivite)
            .Select(s => new SessionDto
            {
                Id = s.Id, EmployeId = s.EmployeId, Login = s.Employe!.Login, Role = s.Employe.Role,
                AdresseIp = s.AdresseIp, OuverteLe = s.OuverteLe, DerniereActivite = s.DerniereActivite, ExpireLe = s.ExpireLe
            })
            .ToListAsync(ct);

        foreach (var s in sessions)
        {
            s.OuverteLe = DateTime.SpecifyKind(s.OuverteLe, DateTimeKind.Utc);
            s.DerniereActivite = DateTime.SpecifyKind(s.DerniereActivite, DateTimeKind.Utc);
            s.ExpireLe = DateTime.SpecifyKind(s.ExpireLe, DateTimeKind.Utc);
            s.Courante = s.Id == sessionCouranteId;
        }
        return new SessionListeDto { Elements = sessions };
    }

    public Task<int> CompterOuvertesAsync(CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        return db.Sessions.CountAsync(s => s.FermeeLe == null && s.ExpireLe > maintenant, ct);
    }

    /// <summary>Fermeture d'une session par un administrateur (jamais la sienne : il se déconnecte).</summary>
    public async Task FermerAsync(Guid id, Guid? sessionCouranteId, CancellationToken ct)
    {
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException("Session", id);

        var maintenant = horloge.GetUtcNow().UtcDateTime;
        if (session.FermeeLe is not null || session.ExpireLe <= maintenant)
            throw new DomainException("Cette session est déjà fermée ou expirée.", CodeSessionFermee);
        if (id == sessionCouranteId)
            throw new DomainException("C'est votre propre session : déconnectez-vous pour la fermer.", CodeSessionCourante);

        session.FermeeLe = maintenant;
        session.Fermeture = FermetureSession.Administrateur;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Déconnexion : ferme la session du jeton présenté (sans effet si elle est déjà fermée).</summary>
    public async Task DeconnecterAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.FermeeLe == null, ct);
        if (session is null) return;
        session.FermeeLe = horloge.GetUtcNow().UtcDateTime;
        session.Fermeture = FermetureSession.Deconnexion;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Marque fermées (sans enregistrer : c'est l'appelant qui enregistre, avec sa propre modification)
    /// toutes les sessions encore ouvertes de l'employé.
    /// </summary>
    public static async Task FermerDeEmployeAsync(
        IStarBankDbContext db, Guid employeId, FermetureSession motif, DateTime instant, CancellationToken ct)
    {
        var ouvertes = await db.Sessions.Where(s => s.EmployeId == employeId && s.FermeeLe == null).ToListAsync(ct);
        foreach (var s in ouvertes)
        {
            s.FermeeLe = instant;
            s.Fermeture = motif;
        }
    }
}
