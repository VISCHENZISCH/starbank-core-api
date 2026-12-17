using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Modules;

namespace StarBank.BackOffice.Navigation;

public sealed record LienMenu(string Libelle, string Url, string Icone, bool Courant, int? Compteur);

public sealed record MenuVue(
    IReadOnlyList<LienMenu> Principal,
    IReadOnlyList<LienMenu> Raccourcis,
    LienMenu? ActionPrincipale,
    string? UrlRecherche,
    string LibelleModule,
    string NomEmploye,
    string Initiales,
    string LibelleRole,
    string Poste,
    string ExpireDans);

/// <summary>
/// Construit la barre latérale et la barre supérieure depuis les modules auxquels l'employé a accès
/// (policy du module évaluée pour l'utilisateur courant).
/// </summary>
public sealed class ConstructeurMenu(CatalogueModules catalogue, IAuthorizationService autorisation, IServiceProvider services, ILogger<ConstructeurMenu> journal)
{
    public const string UrlTableauDeBord = "/";

    public async Task<IReadOnlyList<IModuleBackOffice>> ModulesAccessiblesAsync(HttpContext contexte)
    {
        var accessibles = new List<IModuleBackOffice>();
        foreach (var m in catalogue.Modules)
            if ((await autorisation.AuthorizeAsync(contexte.User, m.PolicyRequise)).Succeeded)
                accessibles.Add(m);
        return accessibles;
    }

    public async Task<MenuVue> ConstruireAsync(HttpContext contexte, string? zoneCourante)
    {
        var modules = await ModulesAccessiblesAsync(contexte);
        var chemin = contexte.Request.Path.Value ?? "/";

        var compteurs = new Dictionary<string, int>();
        foreach (var m in modules)
        {
            try
            {
                foreach (var (cle, valeur) in await m.CompteursAsync(services, contexte.RequestAborted))
                    compteurs[cle] = valeur;
            }
            catch (Exception e)
            {
                journal.LogWarning(e, "Compteurs du module {Module} indisponibles", m.Nom);
            }
        }

        LienMenu Lien(EntreeMenu e) => new(e.Libelle, e.Url, e.Icone, EstCourant(chemin, e.Url),
            e.Cle is not null && compteurs.TryGetValue(e.Cle, out var n) && n > 0 ? n : null);

        var principal = new List<LienMenu>
        {
            new("Tableau de bord", UrlTableauDeBord, "accueil", chemin == UrlTableauDeBord, null)
        };
        principal.AddRange(modules.SelectMany(m => m.Menu).Select(Lien));
        // Un seul élément aria-current (DESIGN.md §6) : les raccourcis ne sont jamais « courants ».
        var raccourcis = modules.SelectMany(m => m.Raccourcis).Select(e => Lien(e) with { Courant = false }).ToList();

        // Module « courant » : celui de la zone affichée, sinon le premier accessible (tableau de bord).
        var courant = modules.FirstOrDefault(m => string.Equals(m.Nom, zoneCourante, StringComparison.OrdinalIgnoreCase))
                      ?? modules.FirstOrDefault();
        var action = courant?.ActionPrincipale is { } a ? Lien(a) : null;

        var nom = contexte.User.NomAffiche();
        var ticket = await contexte.AuthenticateAsync();
        return new MenuVue(
            principal, raccourcis, action,
            modules.Select(m => m.UrlRecherche).FirstOrDefault(u => u is not null),
            courant?.Libelle ?? RolesApi.Libelle(contexte.User.Role()),
            Revendications.NomCourt(nom),
            Revendications.Initiales(nom),
            RolesApi.Libelle(contexte.User.Role()),
            contexte.User.FindFirst(Revendications.Poste)?.Value ?? string.Empty,
            ExpireDans(ticket.Properties?.ExpiresUtc, DateTimeOffset.UtcNow));
    }

    /// <summary>Le lien est courant sur sa page et sur les pages qui en dépendent (/Conseil/Clients/…).</summary>
    public static bool EstCourant(string chemin, string url)
    {
        var cible = url.Split('?', 2)[0].TrimEnd('/');
        if (cible.Length == 0) return chemin == "/";
        var c = chemin.TrimEnd('/');
        return c.Equals(cible, StringComparison.OrdinalIgnoreCase)
               || c.StartsWith(cible + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>« Expire dans 6 h 12 ».</summary>
    public static string ExpireDans(DateTimeOffset? expiration, DateTimeOffset maintenant)
    {
        if (expiration is null) return "Session active";
        var reste = expiration.Value - maintenant;
        if (reste <= TimeSpan.Zero) return "Session expirée";
        return reste.TotalHours >= 1
            ? $"Expire dans {(int)reste.TotalHours} h {reste.Minutes:00}"
            : $"Expire dans {Math.Max(1, (int)Math.Ceiling(reste.TotalMinutes))} min";
    }
}
