namespace StarBank.Domain.Enums;

public enum StatutCourriel
{
    EnAttente,
    Envoye,

    /// <summary>Plus d'essai : trop d'échecs, ou e-mail devenu sans objet.</summary>
    Abandonne
}
