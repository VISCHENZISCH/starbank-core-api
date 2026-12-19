namespace StarBank.Domain.Entities;

public class JournalAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Horodatage { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = string.Empty;
    public string Ressource { get; set; } = string.Empty;
    public string AdresseIp { get; set; } = string.Empty;
    public string Resultat { get; set; } = string.Empty;

    /// <summary>Libellé lisible de l'action, classé par l'API (200 caractères au plus). Vaut l'action pour une route inconnue.</summary>
    public string Libelle { get; set; } = string.Empty;

    /// <summary>Décision irréversible, acte de sécurité ou d'habilitation, export, refus (403, 429) ou échec de connexion.</summary>
    public bool Sensible { get; set; }

    /// <summary>Login, action, libellé, ressource et adresse IP en minuscules sans accents : filtre « q » du journal, en SQL.</summary>
    public string Recherche { get; set; } = string.Empty;

    /// <summary>Motif saisi par l'employé pour une action sensible (désactivation, rejet…), 500 caractères au plus.</summary>
    public string? Motif { get; set; }

    /// <summary>Client concerné par l'action (le sien ou celui d'un de ses comptes) : source du journal de sa fiche.</summary>
    public Guid? ClientId { get; set; }

    // Employé auteur. Null uniquement quand il est inconnu (ex. tentative de connexion sur un login inexistant).
    public Guid? EmployeId { get; set; }
    public Employe? Employe { get; set; }
}
