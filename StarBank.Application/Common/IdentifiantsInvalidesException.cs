namespace StarBank.Application.Common;

/// <summary>Message volontairement identique pour login inconnu, mauvais mot de passe ou compte inactif.</summary>
public class IdentifiantsInvalidesException() : Exception("Login ou mot de passe incorrect.");
