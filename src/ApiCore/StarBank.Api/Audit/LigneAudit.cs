using StarBank.Api.Securite;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;

namespace StarBank.Api.Audit;

/// <summary>
/// Ligne du journal d'audit d'une requête. Une seule fabrique pour les deux écritures possibles :
/// avec l'action (<see cref="AuditTransactionnelAttribute"/>) ou après la réponse (<see cref="AuditMiddleware"/>).
/// </summary>
internal static class LigneAudit
{
    public static JournalAudit Creer(HttpContext ctx, int statut, DateTime horodatage)
    {
        Guid? employeId = ctx.User.Identity?.IsAuthenticated == true ? ctx.User.EmployeId() : null;
        employeId ??= ctx.Items[AuditMiddleware.CleEmployeId] as Guid?;

        var route = (ctx.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? ctx.Request.Path.Value ?? "";
        var ressource = ctx.Request.Path.Value ?? "";
        if (ctx.Items[AuditMiddleware.CleLogin] is string login)
            ressource += $" (login={login})";
        if (ctx.Items[AuditMiddleware.CleComplement] is string complement)
            ressource += $" ({complement})";

        var action = Tronquer(Texte.Nettoyer($"{ctx.Request.Method} {route}"), 100);
        var libelle = Tronquer(ClassementAudit.Libelle(action), 200);
        var ressourceRetenue = Tronquer(Texte.Nettoyer(ressource), 200);
        var adresseIp = Tronquer(ctx.Connection.RemoteIpAddress?.ToString() ?? "inconnue", 45);
        var loginAuteur = ctx.Items[AuditMiddleware.CleLogin] as string ?? ctx.User.FindFirst(Revendications.Login)?.Value;

        return new JournalAudit
        {
            Horodatage = horodatage,
            EmployeId = employeId,
            Action = action,
            Ressource = ressourceRetenue,
            AdresseIp = adresseIp,
            Resultat = statut.ToString(),
            Libelle = libelle,
            Sensible = ClassementAudit.Sensible(action, statut.ToString()),
            Recherche = Tronquer(Texte.PourRecherche(
                string.Join(' ', new[] { loginAuteur, action, libelle, ressourceRetenue, adresseIp }
                    .Where(v => !string.IsNullOrEmpty(v)))), 700),
            ClientId = ctx.Items[AuditMiddleware.CleClientId] as Guid?,
            Motif = ctx.Items[AuditMiddleware.CleMotif] is string motif ? Tronquer(Texte.Nettoyer(motif), 500) : null
        };
    }

    private static string Tronquer(string valeur, int max) => valeur.Length <= max ? valeur : valeur[..max];
}
