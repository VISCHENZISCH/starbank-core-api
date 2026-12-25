using System.Net.Mail;

namespace StarBank.Infrastructure.Courriels;

/// <summary>Serveur d'envoi des e-mails (SMTP). Le mot de passe ne vient que de l'environnement ou des secrets, jamais de Git.</summary>
public class CourrielOptions
{
    public const string Section = "Courriel";

    /// <summary>Vrai : aucun e-mail ne part. Réservé au développement et aux tests.</summary>
    public bool Simulation { get; set; }

    public string Serveur { get; set; } = string.Empty;
    public int Port { get; set; } = 587;

    /// <summary>Connexion chiffrée exigée (STARTTLS). Faux seulement pour un serveur de test sur le réseau interne.</summary>
    public bool Chiffrement { get; set; } = true;

    public string Utilisateur { get; set; } = string.Empty;
    public string MotDePasse { get; set; } = string.Empty;

    public string Expediteur { get; set; } = string.Empty;
    public string NomExpediteur { get; set; } = "StarBank";

    public bool Coherentes() =>
        Simulation || (!string.IsNullOrWhiteSpace(Serveur) && Port is > 0 and <= 65535 && MailAddress.TryCreate(Expediteur, out _));

    /// <summary>Un mot de passe ne circule jamais en clair.</summary>
    public bool IdentifiantsProteges() => Chiffrement || (Utilisateur.Length == 0 && MotDePasse.Length == 0);
}
