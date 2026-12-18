namespace StarBank.BackOffice.RH;

/// <summary>Adresses des pages du module, pour ne les écrire qu'à un seul endroit.</summary>
public static class LiensRH
{
    public const string Employes = "/RH/Employes";
    public const string NouvelEmploye = "/RH/Employes/Nouveau";

    public static string FicheEmploye(Guid id) => $"{Employes}/{id}";
}
