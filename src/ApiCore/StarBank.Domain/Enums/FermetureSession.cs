namespace StarBank.Domain.Enums;

/// <summary>Pourquoi une session d'employé a été fermée (enregistré en chaîne).</summary>
public enum FermetureSession
{
    /// <summary>L'employé s'est déconnecté.</summary>
    Deconnexion,

    /// <summary>Révocation explicite des sessions de l'employé par un administrateur.</summary>
    Revocation,

    /// <summary>Un administrateur a fermé cette session.</summary>
    Administrateur,

    /// <summary>L'employé a été désactivé.</summary>
    Desactivation,

    /// <summary>Le rôle de l'employé a changé : son jeton portait l'ancien.</summary>
    ChangementRole,

    /// <summary>Son mot de passe a été réinitialisé.</summary>
    ReinitialisationMotDePasse,

    /// <summary>Son second facteur a été réinitialisé.</summary>
    ReinitialisationSecondFacteur,

    /// <summary>L'employé a changé son mot de passe : le jeton (provisoire ou non) qui a servi au changement ne vaut plus rien.</summary>
    ChangementMotDePasse
}
