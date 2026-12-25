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

    /// <summary>Codes erronés consécutifs au bout desquels le second facteur est bloqué.</summary>
    public const int EchecsSecondFacteurMax = 5;

    /// <summary>
    /// Fin du délai pour enrôler l'application d'authentification, posée quand le compte attend un enrôlement (création,
    /// réinitialisation du second facteur). Passé ce délai, le mot de passe seul ne permet plus d'enrôler. Null : pas de délai.
    /// </summary>
    public DateTime? EnrolementAvantLe { get; set; }

    /// <summary>Délai laissé pour enrôler l'application d'authentification après la création ou la réinitialisation du compte.</summary>
    public static readonly TimeSpan DelaiEnrolement = TimeSpan.FromHours(72);

    /// <summary>Le compte attend un enrôlement : le mot de passe seul permet de l'enrôler jusqu'à <see cref="EnrolementAvantLe"/>.</summary>
    public void OuvrirEnrolement(DateTime maintenant) => EnrolementAvantLe = maintenant + DelaiEnrolement;

    /// <summary>Vrai si le compte attend encore un enrôlement et que son délai est passé.</summary>
    public bool EnrolementExpire(DateTime maintenant) => !SecondFacteurActif && EnrolementAvantLe is { } limite && limite <= maintenant;

    // ---------- Mot de passe ----------

    /// <summary>Mots de passe erronés consécutifs ; au seuil, le compte est verrouillé quelques minutes.</summary>
    public int EchecsMotDePasse { get; set; }

    /// <summary>Fin du verrouillage après trop de mots de passe erronés ; null si le compte n'est pas verrouillé.</summary>
    public DateTime? VerrouilleJusqua { get; set; }

    /// <summary>Adresse professionnelle, pour recevoir un lien de mot de passe ; nulle si elle n'est pas connue.</summary>
    public string? Email { get; set; }

    // ---------- Lien à usage unique pour choisir son mot de passe ----------

    public static readonly TimeSpan DureeLien = TimeSpan.FromMinutes(15);

    /// <summary>Empreinte (SHA-256) du seul lien valable ; jamais le lien. Un nouveau lien remplace l'ancien, l'usage l'efface.</summary>
    public string? LienEmpreinte { get; private set; }

    public DateTime? LienExpireLe { get; private set; }

    public void PoserLien(string empreinte, DateTime maintenant) => (LienEmpreinte, LienExpireLe) = (empreinte, maintenant + DureeLien);

    public void AnnulerLien() => (LienEmpreinte, LienExpireLe) = (null, null);

    public bool LienUtilisable(DateTime maintenant) => Actif && LienEmpreinte is not null && LienExpireLe > maintenant;

    // Employe 0..1 -- conseiller de --> 0..* Client
    public ICollection<Client> ClientsConseilles { get; set; } = new List<Client>();

    // Employe 1 -- initie --> 0..* Transaction
    public ICollection<Transaction> TransactionsInitiees { get; set; } = new List<Transaction>();

    // Employe 1 -- génère --> 0..* JournalAudit
    public ICollection<JournalAudit> JournauxAudit { get; set; } = new List<JournalAudit>();
}
