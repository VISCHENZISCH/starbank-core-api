namespace StarBank.BackOffice.RH.Employes;

/// <summary>Comment l'employé obtient son mot de passe.</summary>
public enum ModeMotDePasse { Lien, Provisoire }

/// <summary>Carte de choix d'un mode.</summary>
public sealed record ModeVue(string Code, string Libelle, string Description, bool Choisi);

public static class ModesMotDePasse
{
    private const string CodeLien = "lien";
    private const string CodeProvisoire = "provisoire";

    public static ModeMotDePasse? Lire(string? code) => code switch
    {
        CodeLien => ModeMotDePasse.Lien,
        CodeProvisoire => ModeMotDePasse.Provisoire,
        _ => null
    };

    public static string Code(ModeMotDePasse mode) => mode == ModeMotDePasse.Lien ? CodeLien : CodeProvisoire;

    /// <summary>Cartes à proposer ; sans choix valable, la première est cochée.</summary>
    public static IReadOnlyList<ModeVue> Cartes(string? choisi, bool lien = true, bool provisoire = true)
    {
        var modes = new List<ModeMotDePasse>();
        if (lien) modes.Add(ModeMotDePasse.Lien);
        if (provisoire) modes.Add(ModeMotDePasse.Provisoire);
        var coche = Lire(choisi) is { } m && modes.Contains(m) ? m : modes.FirstOrDefault();
        return modes.Select(x => x == ModeMotDePasse.Lien
            ? new ModeVue(CodeLien, "Lien par e-mail", "Conseillé. L'employé choisit seul son mot de passe. Lien valable 15 minutes, une fois.", x == coche)
            : new ModeVue(CodeProvisoire, "Mot de passe provisoire", "Affiché une fois ici, à dire de vive voix. L'employé le change ensuite.", x == coche)).ToList();
    }
}
