using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace StarBank.BackOffice.Commun.Modules;

/// <summary>
/// Contrat d'un module métier du back-office (une Razor Class Library par module).
/// L'hôte découvre les implémentations au démarrage, protège la zone (Area) du module
/// avec <see cref="PolicyRequise"/> et construit le menu à partir de <see cref="Menu"/>.
/// </summary>
public interface IModuleBackOffice
{
    /// <summary>Nom technique, identique au nom de l'Area Razor (ex. « Conseil »).</summary>
    string Nom { get; }

    /// <summary>Libellé affiché dans le fil d'Ariane (ex. « Conseiller »).</summary>
    string Libelle { get; }

    /// <summary>Policy exigée pour toute page du module (voir <see cref="Securite.NomsPolicies"/>).</summary>
    string PolicyRequise { get; }

    /// <summary>Ordre d'affichage dans la barre latérale.</summary>
    int Ordre { get; }

    /// <summary>Page d'accueil du module (utilisée quand l'employé n'a pas de tableau de bord).</summary>
    string UrlAccueil { get; }

    /// <summary>Entrées principales de la barre latérale.</summary>
    IReadOnlyList<EntreeMenu> Menu { get; }

    /// <summary>Section « Raccourcis » de la barre latérale.</summary>
    IReadOnlyList<EntreeMenu> Raccourcis => [];

    /// <summary>Bouton principal de la barre supérieure (un seul par zone).</summary>
    EntreeMenu? ActionPrincipale => null;

    /// <summary>Formulaire de recherche de la barre latérale (GET, paramètre q).</summary>
    string? UrlRecherche => null;

    /// <summary>Questions fréquentes du métier, montrées dans l'écran Aide à ceux qui ont accès au module.</summary>
    IReadOnlyList<RubriqueAide> Aide => [];

    /// <summary>Enregistre les services du module (clients de l'API Core, etc.).</summary>
    void EnregistrerServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>Compteurs affichés en pastille, par <see cref="EntreeMenu.Cle"/>. Ne doit jamais lever.</summary>
    Task<IReadOnlyDictionary<string, int>> CompteursAsync(IServiceProvider services, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int>());
}

/// <param name="Libelle">Texte du lien.</param>
/// <param name="Url">Chemin absolu (ex. /Conseil/Clients).</param>
/// <param name="Icone">Nom d'icône de <see cref="Composants.Icones"/>.</param>
/// <param name="Cle">Clé du compteur éventuel (pastille orange).</param>
/// <param name="Annonce">Phrase de l'écran Notifications pour ce compteur (« 3 transactions attendent votre décision »).</param>
public sealed record EntreeMenu(string Libelle, string Url, string Icone, string? Cle = null, Func<int, string>? Annonce = null);

/// <summary>Une question de l'écran Aide et sa réponse, en texte simple.</summary>
public sealed record RubriqueAide(string Question, string Reponse);
