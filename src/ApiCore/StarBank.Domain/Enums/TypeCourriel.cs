namespace StarBank.Domain.Enums;

/// <summary>Ce que l'e-mail annonce. Le texte est composé à l'envoi, jamais enregistré.</summary>
public enum TypeCourriel
{
    /// <summary>Code d'activation de l'accès en ligne.</summary>
    CodeActivation,

    /// <summary>Alerte envoyée à l'ancienne adresse quand l'e-mail d'un client ou d'un employé change.</summary>
    AlerteChangementAdresse,

    /// <summary>Lien à usage unique : un employé choisit son mot de passe.</summary>
    LienMotDePasse,

    /// <summary>Demande d'ouverture de compte refusée. Le demandeur n'est ni un client ni un employé.</summary>
    RefusOuverture
}
