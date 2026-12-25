using System.ComponentModel.DataAnnotations;
using System.Xml.Serialization;

namespace StarBank.Application.Avatars;

[XmlRoot("Avatars")]
public class AvatarListeDto
{
    [XmlElement("Avatar")]
    public List<AvatarDto> Elements { get; set; } = new();
}

/// <summary>Choix d'un employé, sans les octets de la photo.</summary>
[XmlRoot("Avatar"), XmlType("Avatar")]
public class AvatarDto
{
    public Guid EmployeId { get; set; }

    /// <summary>Nom du dessin ; absent quand l'employé a envoyé sa photo.</summary>
    public string? Dessin { get; set; }
    public Guid Version { get; set; }
}

[XmlRoot("Photo")]
public class PhotoDto
{
    /// <summary>image/jpeg, image/png ou image/webp.</summary>
    public string Type { get; set; } = string.Empty;
    public byte[] Contenu { get; set; } = [];
}

[XmlRoot("ChoixDessin")]
public class ChoixDessinRequest
{
    [Required, StringLength(40), RegularExpression("^[a-z0-9-]+$", ErrorMessage = "Le nom du dessin n'accepte que des minuscules, des chiffres et le tiret.")]
    public string Dessin { get; set; } = string.Empty;
}

[XmlRoot("NouvellePhoto")]
public class NouvellePhotoRequest
{
    /// <summary>Octets de l'image, en base64 dans le XML.</summary>
    [Required] public byte[] Contenu { get; set; } = [];
}
