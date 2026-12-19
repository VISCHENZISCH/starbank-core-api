using StarBank.Domain.Enums;

namespace StarBank.Domain.Entities;

public class Employe
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public string MotDePasseHash { get; set; } = string.Empty;
    public Role Role { get; set; }
    public bool Actif { get; set; } = true;

    /// <summary>Vrai après une réinitialisation : l'employé doit choisir un nouveau mot de passe avant toute autre action.</summary>
    public bool DoitChangerMotDePasse { get; set; }

    /// <summary>Incrémentée pour révoquer d'un coup tous les jetons déjà émis pour cet employé.</summary>
    public int VersionJeton { get; set; }

    /// <summary>Date de création du compte (affichée « entré le » par la RH).</summary>
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;

    /// <summary>Dernière connexion complète (mot de passe puis second facteur).</summary>
    public DateTime? DerniereConnexion { get; set; }

    /// <summary>Adresse du poste de la dernière connexion complète.</summary>
    public string? DerniereAdresseIp { get; set; }

    /// <summary>Clé d'idempotence de la création : un second envoi avec la même clé renvoie ce compte au lieu d'en créer un autre.</summary>
    public Guid? CleCreation { get; set; }

    // ---------- Second facteur (TOTP, RFC 6238) ----------

    /// <summary>Secret TOTP chiffré (AES-256-GCM). Null tant que l'employé ne s'est pas enrôlé, ou après une réinitialisation.</summary>
    public byte[]? SecondFacteurSecret { get; set; }

    /// <summary>Vrai une fois le premier code confirmé : le secret est alors exigé à chaque connexion.</summary>
    public bool SecondFacteurActif { get; set; }

    /// <summary>Dernier pas de temps TOTP accepté : un code déjà utilisé est refusé (anti-rejeu).</summary>
    public long? SecondFacteurDernierPas { get; set; }

    /// <summary>Échecs consécutifs du second facteur ; au-delà du seuil, le second facteur est bloqué jusqu'à réinitialisation.</summary>
    public int EchecsSecondFacteur { get; set; }

    // Employe 0..1 -- conseiller de --> 0..* Client
    public ICollection<Client> ClientsConseilles { get; set; } = new List<Client>();

    // Employe 1 -- initie --> 0..* Transaction
    public ICollection<Transaction> TransactionsInitiees { get; set; } = new List<Transaction>();

    // Employe 1 -- génère --> 0..* JournalAudit
    public ICollection<JournalAudit> JournauxAudit { get; set; } = new List<JournalAudit>();
}
