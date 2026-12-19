using StarBank.Domain.Enums;

namespace StarBank.Domain.Entities;

/// <summary>
/// Une connexion complète d'un employé (mot de passe puis second facteur). Son identifiant est la revendication
/// <c>sid</c> du jeton d'accès : sans session ouverte et non expirée, le jeton est refusé.
/// </summary>
public class SessionEmploye
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeId { get; set; }
    public Employe? Employe { get; set; }

    /// <summary>Adresse du poste à l'ouverture (celle que l'API lit après les en-têtes transmis).</summary>
    public string AdresseIp { get; set; } = string.Empty;

    public DateTime OuverteLe { get; set; }

    /// <summary>Dernière requête authentifiée, mise à jour au plus une fois par minute.</summary>
    public DateTime DerniereActivite { get; set; }

    /// <summary>Expiration du jeton d'accès.</summary>
    public DateTime ExpireLe { get; set; }

    public DateTime? FermeeLe { get; set; }
    public FermetureSession? Fermeture { get; set; }
}
