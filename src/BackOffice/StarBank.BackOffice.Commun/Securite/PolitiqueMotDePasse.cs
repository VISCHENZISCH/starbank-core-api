namespace StarBank.BackOffice.Commun.Securite;

/// <summary>
/// Règles d'un nouveau mot de passe d'employé, copie de celles de l'API Core (Application/Auth/PolitiqueMotDePasse) :
/// l'API les applique de toute façon, le back-office les affiche et les vérifie avant l'envoi.
/// </summary>
public static class PolitiqueMotDePasse
{
    public const int LongueurMin = 12;
    public const int LongueurMax = 128;

    /// <summary>Règles à afficher à l'employé, dans l'ordre.</summary>
    public static IReadOnlyList<string> Regles { get; } =
    [
        $"Entre {LongueurMin} et {LongueurMax} caractères.",
        "Différent du mot de passe actuel.",
        "Confirmation identique au nouveau mot de passe."
    ];

    /// <summary>Règles quand aucun mot de passe actuel n'est demandé (lien reçu par e-mail).</summary>
    public static IReadOnlyList<string> ReglesSansAncien { get; } = [Regles[0], Regles[2]];

    /// <summary>Messages des règles non respectées ; vide si le changement peut être envoyé à l'API.</summary>
    public static IReadOnlyList<string> Verifier(string? ancien, string? nouveau, string? confirmation)
    {
        var erreurs = new List<string>();
        // Comme [Required] côté API : un mot de passe fait seulement d'espaces est absent.
        if (string.IsNullOrWhiteSpace(ancien)) erreurs.Add("Saisissez votre mot de passe actuel.");
        else if (ancien.Length > LongueurMax) erreurs.Add($"Le mot de passe actuel ne dépasse pas {LongueurMax} caractères.");
        erreurs.AddRange(VerifierNouveau(nouveau, confirmation));
        if (!string.IsNullOrWhiteSpace(ancien) && nouveau == ancien) erreurs.Add("Le nouveau mot de passe doit être différent de l'ancien.");
        return erreurs;
    }

    /// <summary>Le nouveau mot de passe seul, sans mot de passe actuel.</summary>
    public static IReadOnlyList<string> VerifierNouveau(string? nouveau, string? confirmation)
    {
        var erreurs = new List<string>();
        if (string.IsNullOrWhiteSpace(nouveau)) erreurs.Add("Saisissez le nouveau mot de passe.");
        else
        {
            if (nouveau.Length < LongueurMin) erreurs.Add($"Le nouveau mot de passe doit compter au moins {LongueurMin} caractères.");
            if (nouveau.Length > LongueurMax) erreurs.Add($"Le nouveau mot de passe ne doit pas dépasser {LongueurMax} caractères.");
            if (confirmation != nouveau) erreurs.Add("La confirmation ne correspond pas au nouveau mot de passe.");
        }
        return erreurs;
    }
}
