namespace StarBank.BackOffice.Conseil;

/// <summary>Adresses des pages du module, pour ne les écrire qu'à un seul endroit.</summary>
public static class LiensConseil
{
    public const string MesClients = "/Conseil/Clients";
    public const string OuvrirCompte = "/Conseil/Clients/OuvrirCompte";
    public const string NouveauClient = "/Conseil/Clients/Nouveau";
    public const string Comptes = "/Conseil/Comptes";
    public const string Virement = "/Conseil/Virement";
    public const string Ouvertures = "/Conseil/Ouvertures";
    public const string AccesEnLigne = "/Conseil/AccesEnLigne";

    /// <summary>Fiche client.</summary>
    public static string FicheClient(Guid id) => $"{MesClients}/{id}";

    /// <summary>Modification des coordonnées depuis la fiche.</summary>
    public static string ModifierClient(Guid id) => $"{MesClients}/{id}/Modifier";

    /// <summary>Détail d'un compte (« /Conseil/Comptes/CPT-0091 »).</summary>
    public static string Compte(string numero) => $"{Comptes}/{Uri.EscapeDataString(numero)}";
}
