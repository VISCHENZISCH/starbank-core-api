using StarBank.Portail.Donnees;

namespace StarBank.Portail.Demandes;

/// <summary>
/// Demande d'ouverture de compte déposée depuis le site. Le portail la dépose seulement : l'API (CoreSync) vient la chercher,
/// et un conseiller vérifiera l'identité avant de créer le client.
/// </summary>
public class DemandeOuverture
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Reference { get; set; } = string.Empty;

    /// <summary>Tirée par le navigateur : un second envoi du même formulaire ne crée pas une seconde demande.</summary>
    public Guid Cle { get; set; }

    public string Pays { get; set; } = string.Empty;
    public Civilite Civilite { get; set; }
    public string Prenom { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public DateOnly DateNaissance { get; set; }
    public string Courriel { get; set; } = string.Empty;
    public string Telephone { get; set; } = string.Empty;
    public string Ville { get; set; } = string.Empty;

    /// <summary>Texte des accords montré au client, pour pouvoir prouver ce qu'il a accepté.</summary>
    public string VersionAccords { get; set; } = string.Empty;
    public DateTime RecueLe { get; set; }

    /// <summary>Posé par l'API quand elle a enregistré la demande ; elle efface la ligne une heure après.</summary>
    public DateTime? ReleveeLe { get; set; }
}
