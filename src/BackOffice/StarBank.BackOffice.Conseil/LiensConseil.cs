namespace StarBank.BackOffice.Conseil;

/// <summary>Adresses des pages du module, pour ne les écrire qu'à un seul endroit.</summary>
public static class LiensConseil
{
    public const string MesClients = "/Conseil/Clients";
    public const string OuvrirCompte = "/Conseil/Clients/OuvrirCompte";

    /// <summary>Fiche client (écran 4).</summary>
    public static string FicheClient(Guid id) => $"{MesClients}/{id}";
}
