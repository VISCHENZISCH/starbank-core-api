using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Application.Employes;

namespace StarBank.Application.Auth;

[XmlRoot("Connexion")]
public class ConnexionRequest
{
    [Required, StringLength(50)] public string Login { get; set; } = string.Empty;
    [Required, StringLength(128)] public string MotDePasse { get; set; } = string.Empty;
}

[XmlRoot("Authentification")]
public class AuthentificationDto
{
    public string Jeton { get; set; } = string.Empty;
    public string TypeJeton { get; set; } = "Bearer";
    public DateTime Expiration { get; set; }
    public EmployeDto Employe { get; set; } = new();
}

[XmlRoot("ChangementMotDePasse")]
public class ChangerMotDePasseRequest
{
    [Required, StringLength(128)] public string AncienMotDePasse { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 12)] public string NouveauMotDePasse { get; set; } = string.Empty;
}
