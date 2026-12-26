using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StarBank.Portail.Consultation;
using StarBank.Portail.Demandes;
using StarBank.Portail.Donnees;
using StarBank.Portail.Identite;

namespace StarBank.Portail.Bff;

public record DemandeActivation(string? NumeroClient, string? Code, string? MotDePasse);
public record DemandeConnexion(string? NumeroClient, string? MotDePasse);
public record DemandeCode(string? Code);

/// <summary>État de la connexion : le site choisit l'écran à montrer d'après l'étape (null : pas de session).</summary>
public record EtatSession(EtapeSession? Etape, Civilite? Civilite = null, string? Prenom = null, string? Nom = null, int? InactiviteSecondes = null);

/// <summary>Les seules adresses que le navigateur appelle, en JSON.</summary>
public static class RoutesPortail
{
    private const int LongueurMax = 128;

    public static void MapperPortail(this IEndpointRouteBuilder app)
    {
        var bff = app.MapGroup("/bff");

        bff.MapGet("/session", async (HttpContext http, PortailDbContext db, CancellationToken ct) =>
        {
            if (http.Features.Get<SessionClient>() is not { } session)
            {
                // Le site s'appuie sur cette réponse pour savoir si l'espace client marche : une base arrêtée doit se voir.
                await db.Clients.AsNoTracking().AnyAsync(ct);
                return new EtatSession(null);
            }
            if (session.Etape != EtapeSession.Ouverte) return new EtatSession(session.Etape);
            var client = await db.Clients.AsNoTracking().FirstAsync(c => c.Id == session.ClientId, ct);
            return new EtatSession(session.Etape, client.Civilite, client.Prenom, client.Nom, (int)ServiceSessions.Inactivite.TotalSeconds);
        }).AllowAnonymous();

        bff.MapPost("/demandes", async ([FromBody] SaisieDemande saisie, ServiceDemandes demandes, CancellationToken ct) =>
        {
            var (recue, erreurs) = await demandes.DeposerAsync(saisie, ct);
            return recue is null ? Reponses.ChampsInvalides(erreurs) : Results.Ok(recue);
        }).AllowAnonymous().RequireRateLimiting(Protections.LimiteDemandes);

        bff.MapPost("/activation", async ([FromBody] DemandeActivation d, HttpContext http, ServiceIdentite identite, ServiceSessions sessions, CancellationToken ct) =>
        {
            if (!Rempli(d.NumeroClient, d.Code, d.MotDePasse)) return Reponses.SaisieInvalide("Remplissez le numéro de client, le code et le mot de passe.");
            return await RepondreAsync(await identite.ActiverAsync(d.NumeroClient!, d.Code!, d.MotDePasse!, ct), Reponses.ActivationRefusee, http, sessions, ct);
        }).AllowAnonymous().RequireRateLimiting(Protections.LimiteEssais);

        bff.MapPost("/connexion", async ([FromBody] DemandeConnexion d, HttpContext http, ServiceIdentite identite, ServiceSessions sessions, CancellationToken ct) =>
        {
            if (!Rempli(d.NumeroClient, d.MotDePasse)) return Reponses.SaisieInvalide("Remplissez le numéro de client et le mot de passe.");
            return await RepondreAsync(await identite.VerifierMotDePasseAsync(d.NumeroClient!, d.MotDePasse!, ct), Reponses.ConnexionRefusee, http, sessions, ct);
        }).AllowAnonymous().RequireRateLimiting(Protections.LimiteEssais);

        // POST et non GET : la réponse contient un secret, et une première demande peut le créer.
        bff.MapPost("/second-facteur/installation", async (HttpContext http, ServiceIdentite identite) =>
            await identite.PreparerEnrolementAsync(Session(http).UtilisateurId) is { } e ? Results.Ok(e) : Reponses.OrigineRefusee())
            .RequireAuthorization(AuthentificationClient.PolitiqueEnCours);

        bff.MapPost("/second-facteur", async ([FromBody] DemandeCode d, HttpContext http, ServiceIdentite identite, ServiceSessions sessions, CancellationToken ct) =>
        {
            if (!Rempli(d.Code)) return Reponses.SaisieInvalide("Saisissez le code à 6 chiffres.");
            return await RepondreAsync(await identite.VerifierCodeAsync(Session(http), d.Code!), Reponses.CodeRefuse, http, sessions, ct);
        }).RequireAuthorization(AuthentificationClient.PolitiqueEnCours).RequireRateLimiting(Protections.LimiteEssais);

        bff.MapPost("/deconnexion", async (HttpContext http, ServiceSessions sessions, CancellationToken ct) =>
        {
            await sessions.FermerAsync(http, ct);
            return new EtatSession(null);
        }).AllowAnonymous();

        bff.MapGet("/comptes", (HttpContext http, LecteurComptes comptes, CancellationToken ct) =>
            comptes.ListerAsync(Session(http).ClientId, ct)).RequireAuthorization(AuthentificationClient.PolitiqueOuverte);

        bff.MapGet("/comptes/{id:guid}/operations", async (Guid id, HttpContext http, LecteurComptes comptes, CancellationToken ct, int page = 1) =>
        {
            if (page is < 1 or > 10_000) return Reponses.SaisieInvalide("Numéro de page invalide.");
            return await comptes.LireAsync(Session(http).ClientId, id, page, ct) is { } p ? Results.Ok(p) : Reponses.Introuvable();
        }).RequireAuthorization(AuthentificationClient.PolitiqueOuverte);
    }

    private static async Task<IResult> RepondreAsync(Resultat r, Func<IResult> refus, HttpContext http, ServiceSessions sessions, CancellationToken ct)
    {
        switch (r.Issue)
        {
            case Issue.AccesGele: return Reponses.AccesGele();
            case Issue.MotDePasseFaible: return Reponses.MotDePasseFaible(r.Detail!);
            case Issue.Refuse: return refus();
        }
        await sessions.OuvrirAsync(http, r.Utilisateur!, r.Etape, ct); // jeton neuf à chaque étape franchie
        return Results.Ok(new EtatSession(r.Etape));
    }

    private static SessionClient Session(HttpContext http) => http.Features.GetRequiredFeature<SessionClient>();

    private static bool Rempli(params string?[] valeurs) => valeurs.All(v => !string.IsNullOrWhiteSpace(v) && v.Length <= LongueurMax);
}
