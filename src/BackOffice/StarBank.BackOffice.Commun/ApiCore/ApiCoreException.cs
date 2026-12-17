using System.Net;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>Échec d'un appel à l'API Core (réseau, délai ou réponse non 2xx).</summary>
public sealed class ApiCoreException(HttpStatusCode? statut, string message, Exception? interne = null)
    : Exception(message, interne)
{
    /// <summary>Nul quand l'API n'a pas répondu (réseau, délai dépassé).</summary>
    public HttpStatusCode? Statut { get; } = statut;

    /// <summary>Code affiché à l'employé : 503 quand l'API ne répond pas.</summary>
    public int CodeAffiche => Statut is null ? 503 : (int)Statut;

    public bool EstIndisponible => Statut is null || (int)Statut.Value >= 500;
}
