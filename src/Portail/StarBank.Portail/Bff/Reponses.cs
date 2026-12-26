namespace StarBank.Portail.Bff;

/// <summary>Erreurs au format ProblemDetails, avec un code stable que le site peut lire.</summary>
public static class Reponses
{
    public static IResult ActivationRefusee() => Erreur(400, "ActivationRefusee",
        "Numéro de client ou code incorrect, ou code expiré. Après 5 essais, demandez un nouveau code à votre conseiller.");

    public static IResult ConnexionRefusee() => Erreur(400, "ConnexionRefusee",
        "Numéro de client ou mot de passe incorrect. Après 5 essais, l'accès est bloqué pendant 15 minutes.");

    public static IResult CodeRefuse() => Erreur(400, "CodeRefuse",
        "Code incorrect ou déjà utilisé. Attendez le code suivant. Après 5 essais, l'accès est bloqué pendant 15 minutes.");

    public static IResult AccesGele() => Erreur(403, "AccesGele", "Votre accès en ligne est suspendu. Contactez votre conseiller.");

    public static IResult MotDePasseFaible(string detail) => Erreur(400, "MotDePasseFaible", detail);

    public static IResult SaisieInvalide(string detail) => Erreur(400, "SaisieInvalide", detail);

    /// <summary>Un message par champ du formulaire.</summary>
    public static IResult ChampsInvalides(Dictionary<string, string> erreurs) =>
        Results.Problem("Vérifiez les champs indiqués.", statusCode: 400,
            extensions: new Dictionary<string, object?> { ["code"] = "ChampsInvalides", ["champs"] = erreurs });

    public static IResult Introuvable() => Erreur(404, "Introuvable", "Ce compte est introuvable.");

    public static IResult TropDEssais() => Erreur(429, "TropDEssais", "Trop d'essais. Patientez une minute.");

    public static IResult OrigineRefusee() => Erreur(403, "OrigineRefusee", "Requête refusée.");

    private static IResult Erreur(int statut, string code, string detail) =>
        Results.Problem(detail, statusCode: statut, extensions: new Dictionary<string, object?> { ["code"] = code });
}
