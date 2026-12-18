namespace StarBank.Domain.Exceptions;

/// <summary>
/// Violation d'une règle métier du domaine.
/// <see cref="Code"/> (facultatif) permet au client de distinguer deux refus sans lire le message
/// (par exemple « DejaTraitee » ou « QuatreYeux » pour une décision sur une transaction).
/// </summary>
public class DomainException(string message, string? code = null) : Exception(message)
{
    public string? Code { get; } = code;
}
