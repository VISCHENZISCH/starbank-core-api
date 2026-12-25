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
    [Required, StringLength(PolitiqueMotDePasse.LongueurMax, MinimumLength = PolitiqueMotDePasse.LongueurMin)] public string NouveauMotDePasse { get; set; } = string.Empty;
}

/// <summary>Étapes possibles après le mot de passe : saisir le code, ou d'abord enrôler l'application d'authentification.</summary>
public static class EtapesConnexion
{
    public const string Code = "Code";
    public const string Enrolement = "Enrolement";
}

/// <summary>Réponse à la connexion : un défi à relever par le code à 6 chiffres. Aucun jeton d'accès à ce stade.</summary>
[XmlRoot("Defi")]
public class DefiDto
{
    /// <summary>Jeton de défi (audience distincte, 5 minutes) : inutilisable comme jeton d'accès.</summary>
    public string Jeton { get; set; } = string.Empty;
    public DateTime Expiration { get; set; }
    public string Etape { get; set; } = EtapesConnexion.Code;
    public EmployeDto Employe { get; set; } = new();

    /// <summary>Présent seulement à l'étape Enrolement.</summary>
    public EnrolementDto? Enrolement { get; set; }
}

public class EnrolementDto
{
    /// <summary>Secret en base32, pour une saisie manuelle.</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>URI otpauth:// à afficher en QR code.</summary>
    public string Uri { get; set; } = string.Empty;
}

[XmlRoot("SecondFacteur")]
public class SecondFacteurRequest
{
    [Required, StringLength(2048)] public string Defi { get; set; } = string.Empty;
    [Required, RegularExpression(@"^\d{6}$", ErrorMessage = "Le code comporte 6 chiffres.")] public string Code { get; set; } = string.Empty;
}

[XmlRoot("Verification")]
public class VerificationRequest
{
    [Required, StringLength(128)] public string MotDePasse { get; set; } = string.Empty;
}

[XmlRoot("ResultatVerification")]
public class ResultatVerificationDto
{
    public bool Valide { get; set; }
}

/// <summary>Mot de passe choisi avec le lien à usage unique.</summary>
[XmlRoot("ChoixMotDePasse")]
public class ChoisirMotDePasseRequest
{
    [Required, StringLength(LienMotDePasse.Longueur, MinimumLength = LienMotDePasse.Longueur)] public string Jeton { get; set; } = string.Empty;

    [Required, StringLength(PolitiqueMotDePasse.LongueurMax, MinimumLength = PolitiqueMotDePasse.LongueurMin)]
    public string NouveauMotDePasse { get; set; } = string.Empty;
}
