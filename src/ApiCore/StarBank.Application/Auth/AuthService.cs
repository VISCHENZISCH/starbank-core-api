using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Employes;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Auth;

public class AuthService(IStarBankDbContext db, IMotDePasseHasher hasher, IJetonService jetons)
{
    public async Task<AuthentificationDto> ConnecterAsync(ConnexionRequest req, CancellationToken ct)
    {
        var employe = await db.Employes.AsNoTracking().FirstOrDefaultAsync(e => e.Login == req.Login, ct);

        // Toujours vérifier (même si le login n'existe pas) pour un temps de réponse constant.
        var motDePasseOk = hasher.Verifier(employe?.MotDePasseHash, req.MotDePasse);
        if (employe is null || !motDePasseOk || !employe.Actif)
            throw new IdentifiantsInvalidesException();

        var jeton = jetons.Generer(employe);
        return new AuthentificationDto
        {
            Jeton = jeton.Jeton,
            Expiration = jeton.Expiration,
            Employe = EmployeDto.From(employe)
        };
    }

    public async Task ChangerMotDePasseAsync(Guid employeId, ChangerMotDePasseRequest req, CancellationToken ct)
    {
        var employe = await db.Employes.FirstOrDefaultAsync(e => e.Id == employeId, ct)
            ?? throw new NotFoundException("Employé", employeId);
        if (!hasher.Verifier(employe.MotDePasseHash, req.AncienMotDePasse))
            throw new IdentifiantsInvalidesException();
        if (req.NouveauMotDePasse == req.AncienMotDePasse)
            throw new DomainException("Le nouveau mot de passe doit être différent de l'ancien.");

        employe.MotDePasseHash = hasher.Hasher(req.NouveauMotDePasse);
        employe.DoitChangerMotDePasse = false;
        await db.SaveChangesAsync(ct);
    }
}
