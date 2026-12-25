namespace StarBank.Domain.Entities;

/// <summary>
/// Image choisie par un employé : un dessin du catalogue du back-office, ou sa photo. Sans ligne, le back-office montre un dessin
/// par défaut. À part de <see cref="Employe"/> : la photo n'est pas chargée à chaque lecture d'un compte.
/// </summary>
public class AvatarEmploye
{
    public Guid EmployeId { get; set; }

    /// <summary>Nom du dessin (« pigeon-gris ») ; null quand l'employé a envoyé sa photo.</summary>
    public string? Dessin { get; set; }

    public byte[]? Photo { get; set; }

    /// <summary>Type MIME reconnu à partir des octets de la photo, jamais celui annoncé par l'expéditeur.</summary>
    public string? TypePhoto { get; set; }

    /// <summary>Change à chaque enregistrement : une photo gardée en mémoire par le back-office se périme ainsi d'elle-même.</summary>
    public Guid Version { get; set; }

    public DateTime ModifieLe { get; set; }

    public Employe Employe { get; set; } = null!;
}
