namespace StarBank.Domain.Entities;

public class Client
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NumeroClient { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Prenom { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Telephone { get; set; } = string.Empty;
    public DateTime DateCreation { get; set; } = DateTime.UtcNow;
    public bool Actif { get; set; } = true;

    // Conseiller (Employe) 0..1
    public Guid? ConseillerId { get; set; }
    public Employe? Conseiller { get; set; }

    // Client 1 -- possède --> 1..* Compte
    public ICollection<Compte> Comptes { get; set; } = new List<Compte>();
}
