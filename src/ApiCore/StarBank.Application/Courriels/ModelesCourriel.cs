namespace StarBank.Application.Courriels;

/// <summary>Textes des e-mails envoyés aux clients.</summary>
public static class ModelesCourriel
{
    public const string SujetCode = "StarBank : votre code d'activation";

    public const string SujetAlerteAdresse = "StarBank : adresse e-mail modifiée";

    public const string MessageAlerteAdresse =
        "L'adresse e-mail de votre dossier StarBank vient d'être modifiée. Si vous n'êtes pas à l'origine de ce changement, contactez votre agence sans attendre.";

    public static string MessageCode(string code) => $"StarBank : votre code d'activation est {code}. Ne le communiquez à personne.";
}
