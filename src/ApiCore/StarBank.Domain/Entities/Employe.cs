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

    // Employe 0..1 -- conseiller de --> 0..* Client
    public ICollection<Client> ClientsConseilles { get; set; } = new List<Client>();

    // Employe 1 -- initie --> 0..* Transaction
    public ICollection<Transaction> TransactionsInitiees { get; set; } = new List<Transaction>();

    // Employe 1 -- génère --> 0..* JournalAudit
    public ICollection<JournalAudit> JournauxAudit { get; set; } = new List<JournalAudit>();
}
