namespace StarBank.Domain.Exceptions;

/// <summary>Violation d'une règle métier du domaine.</summary>
public class DomainException(string message) : Exception(message);
                    