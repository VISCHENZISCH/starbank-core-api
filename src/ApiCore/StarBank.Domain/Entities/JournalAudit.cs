namespace StarBank.Domain.Entities;

public class JournalAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Horodatage { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = string.Empty;
    public string Ressource { get; set; } = string.Empty;
    public string AdresseIp { get; set; } = string.Empty;
    public string Resultat { get; set; } = string.Empty;

    /// <summary>Motif saisi par l'employé pour une action sensible (désactivation, rejet…), 500 caractères au plus.</summary>
    public string? Motif { get; set; }

    // Employé auteur. Null uniquement quand il est inconnu (ex. tentative de connexion sur un login inexistant).
    public Guid? EmployeId { get; set; }
    public Employe? Employe { get; set; }
}
