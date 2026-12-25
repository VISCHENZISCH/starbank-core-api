using Microsoft.AspNetCore.Mvc.RazorPages;
using StarBank.BackOffice.Commun.Modules;
using StarBank.BackOffice.Navigation;

namespace StarBank.BackOffice.Pages;

/// <summary>Questions fréquentes : celles des modules de l'employé, puis celles de la connexion, communes à tous.</summary>
public class AideModel(ConstructeurMenu constructeur) : PageModel
{
    public sealed record Section(string Id, string Titre, IReadOnlyList<RubriqueAide> Rubriques);

    private static readonly Section Connexion = new("connexion", "Connexion et session",
    [
        new("Mon compte est verrouillé.",
            "Après 5 mots de passe erronés, le compte se verrouille 15 minutes. Attendez, ou demandez aux ressources humaines un mot de passe provisoire."),
        new("Le code à 6 chiffres est refusé.",
            "Vérifiez que l'heure du téléphone est réglée automatiquement, puis attendez le code suivant : un code ne sert qu'une fois. Après 5 codes erronés, seul un administrateur peut débloquer la connexion."),
        new("Comment changer mon image ?",
            "Choisissez « Mes paramètres » en bas du menu, puis envoyez votre photo ou prenez un des dessins. Vos collègues voient votre image ; les clients ne la voient pas."),
        new("Je quitte mon poste quelques minutes.",
            "Choisissez « Verrouiller le poste » en bas du menu : la session est fermée. Sinon, elle dure 8 heures au plus."),
        new("Une page affiche une référence d'incident.",
            "Notez-la et transmettez-la à votre administrateur : elle permet de retrouver l'erreur dans le journal."),
    ]);

    public IReadOnlyList<Section> Sections { get; private set; } = [];

    public async Task OnGetAsync() =>
        Sections = (await constructeur.ModulesAccessiblesAsync(HttpContext))
            .Where(m => m.Aide.Count > 0)
            .Select(m => new Section(m.Nom.ToLowerInvariant(), m.Libelle, m.Aide))
            .Append(Connexion)
            .ToList();
}
