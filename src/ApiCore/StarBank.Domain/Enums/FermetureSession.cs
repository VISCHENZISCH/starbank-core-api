namespace StarBank.Domain.Enums;

/// <summary>Pourquoi une session d'employé a été fermée (enregistré en chaîne).</summary>
public enum FermetureSession
{
    /// <summary>L'employé s'est déconnecté.</summary>
    Deconnexion,

    /// <summary>Révocation des sessions de l'employé, désactivation, mot de passe ou second facteur réinitialisé.</summary>
    Revocation,

    /// <summary>Un administrateur a fermé cette session.</summary>
    Administrateur
}
