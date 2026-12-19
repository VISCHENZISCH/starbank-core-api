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

    /// <summary>Date de création du compte (UTC).</summary>
    public DateTime CreeLe { get; set; }

    /// <summary>Dernière connexion complète (UTC) ; absente tant que l'employé ne s'est jamais connecté.</summary>
    public DateTime? DerniereConnexion { get; set; }

    /// <summary>Adresse du poste de la dernière connexion ; absente tant que l'employé ne s'est jamais connecté.</summary>
    public string? DerniereAdresseIp { get; set; }

    /// <summary>Vrai une fois le second facteur enrôlé ; faux = à enrôler à la prochaine connexion.</summary>
    public bool SecondFacteurActif { get; set; }

    /// <summary>Vrai après trop d'échecs de code : seule une réinitialisation par la RH débloque.</summary>
    public bool SecondFacteurBloque { get; set; }

    public const int EchecsSecondFacteurMax = 5;

    internal static EmployeDto From(Employe e) => new()
    {
        Id = e.Id, Matricule = e.Matricule, Nom = e.Nom, Login = e.Login, Role = e.Role, Actif = e.Actif,
        DoitChangerMotDePasse = e.DoitChangerMotDePasse,
        CreeLe = DateTime.SpecifyKind(e.CreeLe, DateTimeKind.Utc),
        DerniereConnexion = e.DerniereConnexion is { } c ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null,
        DerniereAdresseIp = e.DerniereAdresseIp,
        SecondFacteurActif = e.SecondFacteurActif,
        SecondFacteurBloque = e.EchecsSecondFacteur >= EchecsSecondFacteurMax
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
public class NouvelEmployeRequest
{
    [Required, StringLength(20)] public string Matricule { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Nom { get; set; } = string.Empty;
    [Required, StringLength(50)] public string Login { get; set; } = string.Empty;
    [Required, StringLength(PolitiqueMotDePasse.LongueurMax, MinimumLength = PolitiqueMotDePasse.LongueurMin)] public string MotDePasse { get; set; } = string.Empty;
    public Role Role { get; set; }
}

[XmlRoot("ChangementRole")]
public class ChangerRoleRequest
{
    public Role Role { get; set; }
}

/// <summary>Motif obligatoire d'une action sensible sur un compte (lu par l'audit).</summary>
[XmlRoot("ChangementEtat")]
public class ChangementEtatRequest : IValidatableObject
{
    public const int MotifMin = 20;
    public const int MotifMax = 500;

    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => ValiderMotif(Motif);

    internal static IEnumerable<ValidationResult> ValiderMotif(string? motif)
    {
        var longueur = motif?.Trim().Length ?? 0;
        if (longueur is < MotifMin or > MotifMax)
            yield return new ValidationResult($"Le motif doit faire entre {MotifMin} et {MotifMax} caractères.", [nameof(Motif)]);
    }
}

[XmlRoot("Reinitialisation")]
public class ReinitialiserMotDePasseRequest : IValidatableObject
{
    public string Motif { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexte) => ChangementEtatRequest.ValiderMotif(Motif);

    [Required, StringLength(PolitiqueMotDePasse.LongueurMax, MinimumLength = PolitiqueMotDePasse.LongueurMin)] public string NouveauMotDePasse { get; set; } = string.Empty;
}
