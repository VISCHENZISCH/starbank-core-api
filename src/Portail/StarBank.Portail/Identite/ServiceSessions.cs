using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StarBank.Portail.Donnees;

namespace StarBank.Portail.Identite;

public class ServiceSessions(PortailDbContext db, TimeProvider horloge, IOptions<PortailOptions> options)
{
    public const string Cookie = "__Host-starbank-client";

    /// <summary>
    /// Démonstration sans HTTPS seulement : un téléphone du même réseau refuserait un cookie « Secure ».
    /// La démonstration est interdite en production, ce cookie aussi.
    /// </summary>
    public const string CookieDemo = "starbank-client-demo";
    public static readonly TimeSpan Inactivite = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DureeMax = TimeSpan.FromHours(1);

    /// <summary>L'activité n'est réécrite qu'à cet intervalle, pour ne pas toucher la base à chaque lecture.</summary>
    private static readonly TimeSpan PasActivite = TimeSpan.FromSeconds(30);

    private DateTime Maintenant => horloge.GetUtcNow().UtcDateTime;

    /// <summary>Ouvre une session avec un jeton neuf et retire celles du client qui ont expiré.</summary>
    public async Task OuvrirAsync(HttpContext http, Utilisateur utilisateur, EtapeSession etape, CancellationToken ct)
    {
        var limiteActivite = Maintenant - Inactivite;
        var limiteDuree = Maintenant - DureeMax;
        db.Sessions.RemoveRange(await db.Sessions
            .Where(s => s.UtilisateurId == utilisateur.Id && (s.DerniereActivite <= limiteActivite || s.CreeeLe <= limiteDuree)).ToListAsync(ct));
        if (await LireAsync(http, ct) is { } ancienne) db.Sessions.Remove(ancienne);

        var jeton = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        db.Sessions.Add(new SessionClient
        {
            Empreinte = Empreinte(jeton), UtilisateurId = utilisateur.Id, ClientId = utilisateur.ClientId,
            Etape = etape, CreeeLe = Maintenant, DerniereActivite = Maintenant
        });
        await db.SaveChangesAsync(ct);
        http.Response.Cookies.Append(NomCookie(http), jeton, OptionsCookie(http));
    }

    /// <summary>Session du cookie si elle est encore valable et si l'accès du client n'est pas gelé.</summary>
    public async Task<SessionClient?> TrouverAsync(HttpContext http, CancellationToken ct)
    {
        var session = await LireAsync(http, ct);
        if (session is null || session.DerniereActivite <= Maintenant - Inactivite || session.CreeeLe <= Maintenant - DureeMax) return null;
        if (!await db.Clients.AnyAsync(c => c.Id == session.ClientId && c.Acces == EtatAcces.Actif, ct)) return null;

        if (Maintenant - session.DerniereActivite >= PasActivite)
        {
            session.DerniereActivite = Maintenant;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return null; } // fermée au même instant
        }
        return session;
    }

    public async Task FermerAsync(HttpContext http, CancellationToken ct)
    {
        if (await LireAsync(http, ct) is { } session)
        {
            db.Sessions.Remove(session);
            await db.SaveChangesAsync(ct);
        }
        http.Response.Cookies.Delete(NomCookie(http), OptionsCookie(http));
    }

    /// <summary>Prépare la fermeture de toutes les sessions du client ; l'appelant enregistre.</summary>
    public async Task RetirerToutesAsync(Guid utilisateurId, CancellationToken ct) =>
        db.Sessions.RemoveRange(await db.Sessions.Where(s => s.UtilisateurId == utilisateurId).ToListAsync(ct));

    private async Task<SessionClient?> LireAsync(HttpContext http, CancellationToken ct)
    {
        if (http.Request.Cookies[NomCookie(http)] is not { Length: 43 } jeton) return null;
        var empreinte = Empreinte(jeton);
        return await db.Sessions.FirstOrDefaultAsync(s => s.Empreinte == empreinte, ct);
    }

    private static string Empreinte(string jeton) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(jeton)));

    private bool SansHttps(HttpContext http) => options.Value.Demo && !http.Request.IsHttps;

    private string NomCookie(HttpContext http) => SansHttps(http) ? CookieDemo : Cookie;

    private CookieOptions OptionsCookie(HttpContext http) => new() { HttpOnly = true, Secure = !SansHttps(http), SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true };
}
