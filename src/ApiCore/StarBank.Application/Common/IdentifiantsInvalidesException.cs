namespace StarBank.Application.Common;

/// <summary>
/// Message par défaut volontairement identique pour login inconnu, mauvais mot de passe ou compte inactif.
/// Un autre message peut être donné pour le second facteur (code erroné, défi expiré).
/// </summary>
public class IdentifiantsInvalidesException(string message = "Login ou mot de passe incorrect.") : Exception(message);
