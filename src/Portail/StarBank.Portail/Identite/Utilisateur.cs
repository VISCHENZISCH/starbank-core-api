using Microsoft.AspNetCore.Identity;

namespace StarBank.Portail.Identite;

/// <summary>Identité web d'un client. Son nom d'utilisateur est son numéro de client.</summary>
public class Utilisateur : IdentityUser<Guid>
{
    public Guid ClientId { get; set; }
    public DateTime? DerniereConnexion { get; set; }

    /// <summary>Dernier code à usage unique accepté : il ne sert pas deux fois.</summary>
    public string? DernierCode { get; set; }
    public DateTime? DernierCodeLe { get; set; }
}

/// <summary>Suivi du code d'activation en cours : essais ratés et usage unique. Un nouveau code repart de zéro.</summary>
public class EssaisActivation
{
    public Guid ClientId { get; set; }
    public string CodeEmpreinte { get; set; } = string.Empty;
    public int Essais { get; set; }
    public bool Utilise { get; set; }
    public Guid Version { get; set; }
}

public enum EtapeSession
{
    /// <summary>Mot de passe accepté, double authentification à installer.</summary>
    Enrolement,
    /// <summary>Mot de passe accepté, code attendu.</summary>
    SecondFacteur,
    Ouverte
}

/// <summary>Session gardée côté serveur : la fermer la rend inutilisable partout, même si le cookie a été copié.</summary>
public class SessionClient
{
    /// <summary>Empreinte du jeton du cookie ; jamais le jeton.</summary>
    public string Empreinte { get; set; } = string.Empty;
    public Guid UtilisateurId { get; set; }
    public Guid ClientId { get; set; }
    public EtapeSession Etape { get; set; }
    public DateTime CreeeLe { get; set; }
    public DateTime DerniereActivite { get; set; }
}
