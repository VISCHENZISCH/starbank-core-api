using Microsoft.AspNetCore.Http;

namespace StarBank.BackOffice.Commun.Composants;

public static class Htmx
{
    /// <summary>
    /// Requête htmx ordinaire, qui attend un fragment ; une restauration d'historique
    /// (HX-History-Restore-Request) veut la page entière.
    /// </summary>
    public static bool AttendUnFragment(HttpRequest requete) =>
        requete.Headers["HX-Request"] == "true" && requete.Headers["HX-History-Restore-Request"] != "true";

    /// <summary>La réponse dépend de l'en-tête htmx : un cache ne doit jamais servir le fragment à la place de la page.</summary>
    public static void VarierSelonHtmx(HttpResponse reponse) => reponse.Headers.Vary = "HX-Request";
}
