using StarBank.Domain.Common;
using StarBank.Domain.Enums;

namespace StarBank.Domain.Entities;

public class Client
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NumeroClient { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Prenom { get; set; } = string.Empty;

    /// <summary>Vide pour un professionnel, et pour un client dont elle n'a pas été demandée.</summary>
    public Civilite? Civilite { get; set; }
    public string Email { get; set; } = string.Empty;
    public string Telephone { get; set; } = string.Empty;
    public DateTime DateCreation { get; set; } = DateTime.UtcNow;
    public bool Actif { get; set; } = true;

    /// <summary>Adresse postale, en clair (le back-office la masque à l'affichage).</summary>
    public string Adresse { get; set; } = string.Empty;

    /// <summary>Date de naissance d'un particulier, en clair (masquée à l'affichage par le back-office).</summary>
    public DateOnly? DateNaissance { get; set; }

    /// <summary>Numéro du registre du commerce d'un client professionnel.</summary>
    public string? Rccm { get; set; }

    /// <summary>Téléphone réduit à ses chiffres : détection des doublons en SQL. Tenu à jour par le DbContext.</summary>
    public string TelephoneChiffres { get; set; } = string.Empty;

    /// <summary>
    /// Dernier changement de l'adresse e-mail (pas la création) : pendant un délai, aucun code d'accès en ligne n'est
    /// envoyé à la nouvelle adresse, et l'ancienne est avertie. Null si l'adresse n'a jamais changé.
    /// </summary>
    public DateTime? CourrielModifieLe { get; set; }

    /// <summary>
    /// Remplace l'adresse e-mail. Si elle change vraiment (casse et espaces de bord mis à part), note le moment et renvoie
    /// l'ancienne adresse à avertir, ou null si elle était vide ; null aussi si c'est la même adresse.
    /// </summary>
    public string? ChangerCourriel(string nouveau, DateTime maintenant)
    {
        var ancien = Email;
        Email = nouveau;
        if (Texte.MemeCourriel(nouveau, ancien)) return null;
        CourrielModifieLe = maintenant;
        return string.IsNullOrWhiteSpace(ancien) ? null : ancien.Trim();
    }

    /// <summary>Clé d'idempotence de la création : un second envoi avec la même clé renvoie ce client au lieu d'en créer un autre.</summary>
    public Guid? CleCreation { get; set; }

    /// <summary>Moment où la pièce d'identité a été définie (identité vérifiée) ; null tant qu'aucune pièce n'est enregistrée.</summary>
    public DateTime? IdentiteVerifieeLe { get; set; }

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

    /// <param name="le">Moment de la vérification (horloge de l'application) ; l'heure système par défaut.</param>
    public void DefinirPiece(TypePiece type, string numeroNormalise, string empreinte, DateTime? le = null)
    {
        IdentiteVerifieeLe = le ?? DateTime.UtcNow;
        TypePiece = type;
        PieceEmpreinte = empreinte;
        PieceFin = numeroNormalise.Length <= 4 ? numeroNormalise : numeroNormalise[^4..];
    }

    /// <summary>Accès en ligne du client ; null tant qu'aucune demande n'a été activée.</summary>
    public AccesEnLigne? Acces { get; set; }

    // Client 1 -- possède --> 1..* Compte
    public ICollection<Compte> Comptes { get; set; } = new List<Compte>();
}
