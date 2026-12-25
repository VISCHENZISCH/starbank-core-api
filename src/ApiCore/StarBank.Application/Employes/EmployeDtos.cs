using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;
using StarBank.Application.Auth;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Employes;

[XmlRoot("Employe"), XmlType("Employe")]
public class EmployeDto
{
    public Guid Id { get; set; }
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public Role Role { get; set; }
    public bool Actif { get; set; }
    public bool DoitChangerMotDePasse { get; set; }

    /// <summary>Adresse professionnelle ; présente seulement dans les réponses de gestion des employés.</summary>
    public string? Email { get; set; }

    /// <summary>Date de création du compte (UTC).</summary>
    public DateTime CreeLe { get; set; }

    /// <summary>Dernière connexion complète (UTC) ; absente tant que l'employé ne s'est jamais connecté.</summary>
    public DateTime? DerniereConnexion { get; set; }

    /// <summary>Adresse du poste de la dernière connexion ; absente tant que l'employé ne s'est jamais connecté.</summary>
    public string? DerniereAdresseIp { get; set; }

    /// <summary>Vrai une fois le second facteur enrôlé ; faux = à enrôler à la prochaine connexion.</summary>
    public bool SecondFacteurActif { get; set; }

    /// <summary>Vrai après trop d'échecs de code : seule une réinitialisation par un administrateur débloque.</summary>
    public bool SecondFacteurBloque { get; set; }

    /// <summary>Pour la gestion des employés : avec l'adresse e-mail, absente des réponses de connexion.</summary>
    internal static EmployeDto PourGestion(Employe e)
    {
        var dto = From(e);
        dto.Email = e.Email;
        return dto;
    }

    internal static EmployeDto From(Employe e) => new()
    {
        Id = e.Id, Matricule = e.Matricule, Nom = e.Nom, Login = e.Login, Role = e.Role, Actif = e.Actif,
        DoitChangerMotDePasse = e.DoitChangerMotDePasse,
        CreeLe = DateTime.SpecifyKind(e.CreeLe, DateTimeKind.Utc),
        DerniereConnexion = e.DerniereConnexion is { } c ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null,
        DerniereAdresseIp = e.DerniereAdresseIp,
        SecondFacteurActif = e.SecondFacteurActif,
        SecondFacteurBloque = e.EchecsSecondFacteur >= Employe.EchecsSecondFacteurMax
    };
}

[XmlRoot("Journal")]
public class JournalEmployeDto
{
    [XmlElement("Entree")]
    public List<EntreeJournalDto> Entrees { get; set; } = new();
}

/// <summary>Une ligne du journal d'audit qui concerne un employé.</summary>
public class EntreeJournalDto
{
    public DateTime Horodatage { get; set; }

    /// <summary>Login de l'auteur ; « inconnu » quand l'appel n'était pas authentifié.</summary>
    public string Auteur { get; set; } = "inconnu";

    /// <summary>Méthode et route (« POST api/employes/{id:guid}/desactiver »).</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Code HTTP de la réponse.</summary>
    public string Resultat { get; set; } = string.Empty;

    public string? Motif { get; set; }
}

[XmlRoot("Employes")]
public class EmployeListeDto
{
    [XmlElement("Employe")]
    public List<EmployeDto> Elements { get; set; } = new();
}

[XmlRoot("NouvelEmploye")]
public class NouvelEmployeRequest : IValidatableObject
{
    [Required, StringLength(20)] public string Matricule { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Nom { get; set; } = string.Empty;
    /// <summary>Lettres sans accent, chiffres, point, tiret et soulignement : lisible sans ambiguïté dans le journal d'audit.</summary>
    [Required, StringLength(50), RegularExpression("^[A-Za-z0-9._-]+$", ErrorMessage = "L'identifiant n'accepte que des lettres sans accent, des chiffres, le point, le tiret et le soulignement.")]
    public string Login { get; set; } = string.Empty;

    /// <summary>Adresse professionnelle. Sans mot de passe provisoire, l'employé y reçoit un lien pour choisir le sien.</summary>
    [StringLength(255)] public string? Email { get; set; }

    /// <summary>Mot de passe provisoire ; vide : un lien est envoyé à <see cref="Email"/>.</summary>
    [StringLength(PolitiqueMotDePasse.LongueurMax)] public string? MotDePasse { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte)
    {
        var email = !string.IsNullOrWhiteSpace(Email);
        if (email && !ModifierCourrielRequest.AdresseValide(Email))
            yield return new ValidationResult(ModifierCourrielRequest.MessageAdresse, [nameof(Email)]);
        if (string.IsNullOrEmpty(MotDePasse) ? !email : MotDePasse.Length < PolitiqueMotDePasse.LongueurMin)
            yield return new ValidationResult(
                $"Indiquez une adresse e-mail, ou un mot de passe provisoire d'au moins {PolitiqueMotDePasse.LongueurMin} caractères.", [nameof(MotDePasse)]);
    }

    /// <summary>Nullable : un rôle absent est refusé (400) au lieu de valoir Guichetier par défaut.</summary>
    [Required] public Role? Role { get; set; }
}

[XmlRoot("ChangementRole")]
public class ChangerRoleRequest : IValidatableObject
{
    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => Common.Motif.Verifier(Motif);

    /// <summary>Nullable : un rôle absent est refusé (400) au lieu de valoir Guichetier par défaut.</summary>
    [Required] public Role? Role { get; set; }
}

/// <summary>Motif obligatoire d'une action sensible sur un compte (lu par l'audit).</summary>
[XmlRoot("ChangementEtat")]
public class ChangementEtatRequest : IValidatableObject
{
    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => Common.Motif.Verifier(Motif);
}

/// <summary>Nouvelle adresse e-mail d'un employé ; vide pour la retirer.</summary>
[XmlRoot("ModificationCourriel")]
public class ModifierCourrielRequest : IValidatableObject
{
    public const string MessageAdresse = "Adresse e-mail invalide.";

    [StringLength(255)] public string? Email { get; set; }
    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte)
    {
        foreach (var erreur in Common.Motif.Verifier(Motif)) yield return erreur;
        if (!string.IsNullOrWhiteSpace(Email) && !AdresseValide(Email)) yield return new ValidationResult(MessageAdresse, [nameof(Email)]);
    }

    /// <summary>Une adresse seule : ni nom affiché, ni espace.</summary>
    internal static bool AdresseValide(string? email) =>
        email?.Trim() is { } a && System.Net.Mail.MailAddress.TryCreate(a, out var lue) && lue.Address == a && !a.Any(char.IsWhiteSpace);
}

[XmlRoot("Reinitialisation")]
public class ReinitialiserMotDePasseRequest : IValidatableObject
{
    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => Common.Motif.Verifier(Motif);

    [Required, StringLength(PolitiqueMotDePasse.LongueurMax, MinimumLength = PolitiqueMotDePasse.LongueurMin)] public string NouveauMotDePasse { get; set; } = string.Empty;
}
