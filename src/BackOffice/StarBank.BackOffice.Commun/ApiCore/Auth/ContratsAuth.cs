using System.Xml.Serialization;

namespace StarBank.BackOffice.Commun.ApiCore.Auth;

// Copies des contrats XML de l'API Core (StarBank.Application.Auth / Employes).
// Le back-office ne référence aucun projet de l'API : seul le format XML est partagé.

[XmlRoot("Connexion")]
public sealed class ConnexionRequete
{
    public string Login { get; set; } = string.Empty;
    public string MotDePasse { get; set; } = string.Empty;
}

[XmlRoot("Authentification")]
public sealed class Authentification
{
    public string Jeton { get; set; } = string.Empty;
    public string TypeJeton { get; set; } = "Bearer";
    public DateTime Expiration { get; set; }
    public EmployeApi Employe { get; set; } = new();
}

[XmlType("Employe")]
public sealed class EmployeApi
{
    public Guid Id { get; set; }
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;

    /// <summary>Guichetier, Conseiller, Comptable, RH ou Administrateur.</summary>
    public string Role { get; set; } = string.Empty;
    public bool Actif { get; set; }
    public bool DoitChangerMotDePasse { get; set; }
}
