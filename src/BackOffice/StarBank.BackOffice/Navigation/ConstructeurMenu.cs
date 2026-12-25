using StarBank.BackOffice.Securite;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Modules;

namespace StarBank.BackOffice.Navigation;

public sealed record LienMenu(string Libelle, string Url, string Icone, bool Courant, int? Compteur);

/// <summary>Un métier dans la barre latérale. Avec un seul métier, le groupe s'affiche sans titre, toujours ouvert.</summary>
/// <param name="Compteur">Somme des pastilles du groupe, montrée quand il est replié.</param>
public sealed record GroupeMenu(string Libelle, bool Ouvert, IReadOnlyList<LienMenu> Liens, IReadOnlyList<LienMenu> Raccourcis, int? Compteur);

/// <summary>Une ligne de l'écran Notifications : ce qui attend, et où le traiter.</summary>
public sealed record AnnonceVue(string Texte, string Module, string Url, string Icone);

/// <summary>Temps restant avant la fermeture automatique, en bas du menu. js/confirmation.js le tient à jour sans recharger la page.</summary>
/// <param name="Secondes">Null quand l'heure de fin est inconnue.</param>
/// <param name="Pourcent">Part restante de la durée totale (anneau).</param>
public sealed record SessionMenu(string Libelle, string Reste, int? Secondes, int Duree, int Pourcent, bool Bientot);

/// <param name="Annonces">Ce qui attend l'employé, tiré des pastilles du menu.</param>
/// <param name="Statut">« Administrateur » ou « Employé », écrit à côté de l'image dans la barre supérieure.</param>
/// <param name="AnnoncesIllisibles">Entrées dont le compteur n'a pas pu être lu : « rien à traiter » serait faux.</param>
public sealed record MenuVue(
    IReadOnlyList<GroupeMenu> Groupes,
    IReadOnlyList<AnnonceVue> Annonces,
    IReadOnlyList<string> AnnoncesIllisibles,
    LienMenu? ActionPrincipale,
    string? UrlRecherche,
    string LibelleModule,
    Guid EmployeId,
    string Statut,
    string LibelleRole,
    string Poste,
    SessionMenu Session,
    string Aujourdhui)
{
    public bool Administrateur => Statut == "Administrateur";
}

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

    private Task<MenuVue>? _menu;

    /// <summary>Le menu de la requête, construit une fois : l'écran Notifications et la mise en page lisent les mêmes compteurs.</summary>
    public Task<MenuVue> ConstruireAsync(HttpContext contexte, string? zoneCourante) => _menu ??= LireAsync(contexte, zoneCourante);

    private async Task<MenuVue> LireAsync(HttpContext contexte, string? zoneCourante)
    {
        var modules = await ModulesAccessiblesAsync(contexte);
        var chemin = contexte.Request.Path.Value ?? "/";

        var compteurs = new Dictionary<string, int>();
        // Ensemble et non l'un après l'autre : quand l'API ne répond pas, la page n'attend qu'un délai, pas un par module.
        foreach (var lus in await Task.WhenAll(modules.Select(m => LireCompteursAsync(m, contexte.RequestAborted))))
            foreach (var (cle, valeur) in lus)
                compteurs[cle] = valeur;

        LienMenu Lien(EntreeMenu e) => new(e.Libelle, e.Url, e.Icone, EstCourant(chemin, e.Url),
            e.Cle is not null && compteurs.TryGetValue(e.Cle, out var n) && n > 0 ? n : null);

        // Module « courant » : celui de la zone affichée, sinon le premier du menu (l'administration, pour un administrateur).
        var courant = modules.FirstOrDefault(m => string.Equals(m.Nom, zoneCourante, StringComparison.OrdinalIgnoreCase))
                      ?? modules.OrderByDescending(m => m.PolicyRequise == NomsPolicies.Admin).FirstOrDefault();
        // Le tableau de bord « / » est celui du conseiller : les autres métiers y seraient seulement redirigés vers leur page d'accueil.
        // L'administrateur a déjà le sien : celui du conseiller s'appelle alors « Vue d'ensemble », pour ne pas afficher deux fois le même nom.
        var plusieurs = modules.Count > 1;
        var groupes = modules.OrderByDescending(m => m.PolicyRequise == NomsPolicies.Admin).Select(m =>
        {
            var liens = m.Menu.Select(Lien).ToList();
            if (m.PolicyRequise == NomsPolicies.Conseiller)
                liens.Insert(0, new(plusieurs ? "Vue d'ensemble" : "Tableau de bord", UrlTableauDeBord, plusieurs ? "graphique" : "accueil", chemin == UrlTableauDeBord, null));
            // Un seul élément aria-current (DESIGN.md §6) : les raccourcis ne sont jamais « courants ».
            var raccourcis = m.Raccourcis.Select(e => Lien(e) with { Courant = false }).ToList();
            var total = liens.Sum(l => l.Compteur ?? 0);
            return new GroupeMenu(m.Libelle, !plusieurs || liens.Any(l => l.Courant) || (chemin != UrlTableauDeBord && m == courant), liens, raccourcis, total > 0 ? total : null);
        }).ToList();
        var action = courant?.ActionPrincipale is { } a ? Lien(a) : null;

        var suivies = modules.SelectMany(m => m.Menu.Where(e => e is { Cle: not null, Annonce: not null }).Select(e => (Module: m, Entree: e))).ToList();
        var annonces = suivies
            .Where(s => compteurs.GetValueOrDefault(s.Entree.Cle!) > 0)
            .Select(s => new AnnonceVue(s.Entree.Annonce!(compteurs[s.Entree.Cle!]), s.Module.Libelle, s.Entree.Url, s.Entree.Icone))
            .ToList();
        var illisibles = suivies.Where(s => !compteurs.ContainsKey(s.Entree.Cle!)).Select(s => s.Entree.Libelle).ToList();

        var ticket = await contexte.AuthenticateAsync();
        return new MenuVue(
            groupes, annonces, illisibles, action,
            modules.Select(m => m.UrlRecherche).FirstOrDefault(u => u is not null),
            courant?.Libelle ?? RolesApi.Libelle(contexte.User.Role()),
            contexte.User.EmployeId(),
            contexte.User.Role() == RolesApi.Administrateur ? "Administrateur" : "Employé",
            RolesApi.Libelle(contexte.User.Role()),
            ReseauInterne.NomCourt(contexte.User.FindFirst(Revendications.Poste)?.Value ?? string.Empty),
            Session(ticket.Properties?.IssuedUtc, ticket.Properties?.ExpiresUtc, DateTimeOffset.UtcNow),
            Format.DateHeure(DateTimeOffset.UtcNow).Split(',')[0]);
    }

    private async Task<IEnumerable<KeyValuePair<string, int>>> LireCompteursAsync(IModuleBackOffice module, CancellationToken ct)
    {
        try
        {
            return await module.CompteursAsync(services, ct);
        }
        catch (Exception e)
        {
            journal.LogWarning(e, "Compteurs du module {Module} indisponibles", module.Nom);
            return [];
        }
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

    /// <summary>« Fin de session dans » « 6 h 12 ». Mêmes règles dans js/confirmation.js. Dans la dernière demi-heure, le bloc change de couleur et de texte.</summary>
    public static SessionMenu Session(DateTimeOffset? debut, DateTimeOffset? fin, DateTimeOffset maintenant)
    {
        if (fin is null) return new("Session", "Ouverte", null, 0, 100, false);
        var duree = (int)(debut is { } d && d < fin ? fin.Value - d : TimeSpan.FromHours(8)).TotalSeconds;
        var secondes = Math.Max(0, (int)(fin.Value - maintenant).TotalSeconds);
        var minutes = (secondes + 59) / 60;
        return new(
            secondes == 0 ? "Session" : secondes <= 1800 ? "Session bientôt fermée" : "Fin de session dans",
            secondes == 0 ? "Expirée" : secondes >= 3600 ? $"{secondes / 3600} h {secondes % 3600 / 60:00}" : $"{minutes} min",
            secondes, duree, Math.Clamp(secondes * 100 / duree, 0, 100), secondes <= 1800);
    }
}
