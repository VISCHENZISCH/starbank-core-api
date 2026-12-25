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

/// <summary>Étapes du défi renvoyé par l'API Core après le mot de passe.</summary>
public static class EtapesConnexion
{
    public const string Code = "Code";
    public const string Enrolement = "Enrolement";
}

/// <summary>
/// Réponse à POST api/auth/connexion : un défi, pas encore de jeton d'accès.
/// Le jeton de défi reste côté serveur (ConnexionsEnAttente), jamais dans le navigateur.
/// </summary>
[XmlRoot("Defi")]
public sealed class Defi
{
    public string Jeton { get; set; } = string.Empty;
    public DateTime Expiration { get; set; }

    /// <summary><see cref="EtapesConnexion.Code"/> ou <see cref="EtapesConnexion.Enrolement"/>.</summary>
    public string Etape { get; set; } = EtapesConnexion.Code;
    public EmployeApi Employe { get; set; } = new();

    /// <summary>Présent seulement à l'étape Enrolement.</summary>
    public EnrolementApi? Enrolement { get; set; }
}

[XmlType("Enrolement")]
public sealed class EnrolementApi
{
    /// <summary>Secret en base32 (saisie manuelle).</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>URI otpauth:// à afficher en QR code.</summary>
    public string Uri { get; set; } = string.Empty;
}

[XmlRoot("SecondFacteur")]
public sealed class SecondFacteurRequete
{
    public string Defi { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
}

[XmlRoot("Verification")]
public sealed class VerificationRequete
{
    public string MotDePasse { get; set; } = string.Empty;
}

[XmlRoot("ChangementMotDePasse")]
public sealed class ChangementMotDePasseRequete
{
    public string AncienMotDePasse { get; set; } = string.Empty;
    public string NouveauMotDePasse { get; set; } = string.Empty;
}

[XmlRoot("ChoixMotDePasse")]
public sealed class ChoixMotDePasseRequete
{
    public string Jeton { get; set; } = string.Empty;
    public string NouveauMotDePasse { get; set; } = string.Empty;
}

[XmlRoot("ResultatVerification")]
public sealed class ResultatVerification
{
    public bool Valide { get; set; }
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
