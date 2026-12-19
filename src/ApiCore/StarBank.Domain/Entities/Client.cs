using StarBank.Domain.Enums;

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

    public TypeClient Type { get; set; } = TypeClient.Particulier;

    /// <summary>Pièce d'identité : seuls l'empreinte (HMAC-SHA256 hex du numéro normalisé) et les 4 derniers caractères sont conservés, jamais le numéro.</summary>
    public TypePiece? TypePiece { get; set; }
    public string? PieceEmpreinte { get; set; }
    public string? PieceFin { get; set; }

    /// <summary>Prénom et nom en minuscules sans accents, pour la recherche. Tenu à jour par le DbContext à chaque enregistrement.</summary>
    public string NomRecherche { get; set; } = string.Empty;

    // Conseiller (Employe) 0..1
    public Guid? ConseillerId { get; set; }
    public Employe? Conseiller { get; set; }

    public void DefinirPiece(TypePiece type, string numeroNormalise, string empreinte)
    {
        TypePiece = type;
        PieceEmpreinte = empreinte;
        PieceFin = numeroNormalise.Length <= 4 ? numeroNormalise : numeroNormalise[^4..];
    }

    // Client 1 -- possède --> 1..* Compte
    public ICollection<Compte> Comptes { get; set; } = new List<Compte>();
}
