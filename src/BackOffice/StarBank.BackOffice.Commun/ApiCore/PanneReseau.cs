using System.Net;
using System.Net.Http;
using System.Security.Authentication;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>Traduit un échec de liaison avec l'API Core en une cause lisible dans les journaux : quoi vérifier, sans pile d'appels à déchiffrer.</summary>
public static class PanneReseau
{
    public static string Decrire(Exception e) => e switch
    {
        OperationCanceledException => "aucune réponse dans le délai (route absente vers le réseau de l'API, ou pare-feu qui bloque).",
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } or { InnerException: AuthenticationException } =>
            "certificat TLS refusé (autorité interne non reconnue, certificat expiré ou adresse absente du certificat).",
        HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } => "nom d'hôte introuvable (ApiCore:BaseUrl).",
        HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError } => "connexion impossible (API arrêtée, port fermé, route absente ou pare-feu).",
        _ => "liaison interrompue.",
    };

    /// <summary>Réponse inattendue à GET /health : le statut dit quel maillon a répondu.</summary>
    public static string Decrire(HttpStatusCode statut) => statut switch
    {
        HttpStatusCode.Forbidden => "403 : le nginx de l'API refuse l'adresse de ce serveur (directive allow).",
        HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout => $"{(int)statut} : nginx répond, mais l'API derrière lui est arrêtée.",
        HttpStatusCode.ServiceUnavailable => "503 : l'API démarre ou se dit en mauvais état.",
        HttpStatusCode.NotFound => "404 : l'adresse répond, mais ce n'est pas l'API Core (ApiCore:BaseUrl).",
        _ => $"réponse {(int)statut} inattendue.",
    };
}
