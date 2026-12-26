using StarBank.Domain.Enums;

namespace StarBank.Domain.Entities;

/// <summary>
/// Accès en ligne d'un client (au plus un). Le code d'activation n'est jamais conservé : seule son empreinte l'est,
/// et un nouveau code remplace l'ancien.
/// </summary>
public class AccesEnLigne
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Client? Client { get; set; }

    public EtatAcces Etat { get; set; } = EtatAcces.Actif;
    public DateTime ActiveLe { get; set; } = DateTime.UtcNow;
    public DateTime? DerniereConnexion { get; set; }
    public bool DoubleAuthentification { get; set; }

    /// <summary>Un code trouvé plus tard dans une boîte e-mail ne doit plus rien ouvrir.</summary>
    public static readonly TimeSpan DureeCode = TimeSpan.FromHours(48);

    /// <summary>Empreinte (HMAC) du dernier code d'activation envoyé par e-mail ; jamais le code. CoreSync la copie au portail, qui vérifie le code.</summary>
    public string? CodeEmpreinte { get; set; }
    public DateTime? CodeEnvoyeLe { get; set; }
    public DateTime? CodeExpireLe { get; set; }

    public void PoserCode(string empreinte, DateTime maintenant)
    {
        CodeEmpreinte = empreinte;
        CodeEnvoyeLe = maintenant;
        CodeExpireLe = maintenant + DureeCode;
    }

    /// <summary>Le dernier code cesse de fonctionner, avant même que le suivant parte.</summary>
    public void AnnulerCode() => CodeEmpreinte = null;
}
