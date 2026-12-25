namespace StarBank.Application.Courriels;

/// <summary>Textes des e-mails envoyés aux clients et aux employés.</summary>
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

    public static string MessageCode(string code) => $"StarBank : votre code d'activation est {code}. Ne le communiquez à personne.";
}
