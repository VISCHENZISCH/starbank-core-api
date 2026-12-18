namespace StarBank.Application.Common;

/// <summary>Employé authentifié mais sans le droit d'agir sur cette ressource précise (→ 403).</summary>
public class AccesRefuseException(string message) : Exception(message);
