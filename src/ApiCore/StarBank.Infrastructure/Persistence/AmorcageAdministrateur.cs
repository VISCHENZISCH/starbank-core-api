using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StarBank.Application.Abstractions;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Infrastructure.Persistence;

/// <summary>
/// Crée le premier administrateur au démarrage s'il n'existe aucun administrateur actif,
/// à partir de la section de configuration « Amorcage:Administrateur ».
/// Sans cette section, rien n'est fait.
/// </summary>
public static class AmorcageAdministrateur
{
    public static async Task AmorcerAdministrateurAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>().GetSection("Amorcage:Administrateur");
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("StarBank.Amorcage");

        var login = config["Login"];
        var motDePasse = config["MotDePasse"];
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(motDePasse))
            return;

        var db = scope.ServiceProvider.GetRequiredService<StarBankDbContext>();
        if (await db.Employes.AnyAsync(e => e.Role == Role.Administrateur && e.Actif, ct))
            return;
        if (await db.Employes.AnyAsync(e => e.Login == login, ct))
        {
            logger.LogWarning("Amorçage ignoré : le login '{Login}' existe déjà sans être administrateur actif.", login);
            return;
        }

        var hasher = scope.ServiceProvider.GetRequiredService<IMotDePasseHasher>();
        db.Employes.Add(new Employe
        {
            Matricule = config["Matricule"] ?? "ADM0001",
            Nom = config["Nom"] ?? "Administrateur",
            Login = login,
            MotDePasseHash = hasher.Hasher(motDePasse),
            Role = Role.Administrateur,
            // Pas de délai d'enrôlement (EnrolementAvantLe nul) : personne d'autre ne pourrait rouvrir ce compte s'il expirait.
            DoitChangerMotDePasse = true // mot de passe lu dans la configuration : provisoire, comme tout mot de passe choisi pour autrui
        });
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Administrateur initial '{Login}' créé. Changez son mot de passe et retirez la section Amorcage.", login);
    }
}
