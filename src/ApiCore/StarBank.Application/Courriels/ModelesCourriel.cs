namespace StarBank.Application.Courriels;

/// <summary>Textes des e-mails envoyés aux clients, aux demandeurs et aux employés.</summary>
public static class ModelesCourriel
{
    public const string SujetCode = "StarBank : votre code d'activation";

    public const string SujetAlerteAdresse = "StarBank : adresse e-mail modifiée";

    public const string MessageAlerteAdresse =
        "L'adresse e-mail de votre dossier StarBank vient d'être modifiée. Si vous n'êtes pas à l'origine de ce changement, contactez votre agence sans attendre.";

    public const string MessageAlerteAdresseEmploye =
        "L'adresse e-mail de votre compte employé StarBank vient d'être modifiée. Si vous n'êtes pas au courant de ce changement, prévenez les ressources humaines sans attendre.";

    public const string SujetLien = "StarBank : choisissez votre mot de passe";

    /// <summary>L'identifiant de connexion n'y figure pas : qui intercepte l'e-mail ne sait pas à quel compte il sert.</summary>
    public static string MessageLien(string lien, int minutes) =>
        $"Bonjour,\n\nOuvrez ce lien pour choisir le mot de passe de votre compte employé StarBank :\n\n{lien}\n\n" +
        $"Il ne sert qu'une fois et expire dans {minutes} minutes. Passé ce délai, demandez-en un autre aux ressources humaines.\n\n" +
        "Si vous n'attendiez pas cet e-mail, n'ouvrez pas le lien et prévenez les ressources humaines.";

    /// <summary>Aucun lien : le site apprend aux clients à ne jamais en suivre un dans un e-mail de la banque.</summary>
    public static string MessageCode(string numeroClient, string code, int heures) =>
        "Bonjour,\n\nVotre accès à l'espace client StarBank est prêt.\n\n" +
        $"Numéro de client : {numeroClient}\nCode d'activation : {code}\n\n" +
        "Ouvrez le site StarBank en tapant vous-même son adresse, puis « Espace client » et « Activer mon accès ». Vous choisirez votre mot de passe.\n\n" +
        $"Le code ne sert qu'une fois et expire dans {heures} heures. Passé ce délai, demandez-en un autre à votre conseiller.\n\n" +
        "Ne communiquez ce code à personne : StarBank ne vous le demandera jamais.";

    public const string SujetRefusOuverture = "StarBank : votre demande d'ouverture de compte";

    public const string MessageRefusOuverture =
        "Bonjour,\n\nVotre demande d'ouverture de compte n'a pas pu être acceptée. Vos informations ont été effacées de cette demande.\n\n" +
        "Pour en connaître la raison, ou si vous êtes déjà client StarBank, adressez-vous à votre agence avec une pièce d'identité.";
}
