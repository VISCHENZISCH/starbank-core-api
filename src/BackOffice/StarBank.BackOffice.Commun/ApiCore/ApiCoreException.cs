using System.Net;

namespace StarBank.BackOffice.Commun.ApiCore;

/// <summary>Échec d'un appel à l'API Core (réseau, délai ou réponse non 2xx).</summary>
public sealed class ApiCoreException(HttpStatusCode? statut, string message, Exception? interne = null, ProblemeApi? probleme = null)
    : Exception(message, interne)
{
    /// <summary>Nul quand l'API n'a pas répondu (réseau, délai dépassé).</summary>
    public HttpStatusCode? Statut { get; } = statut;

    /// <summary>Corps ProblemDetails de la réponse, s'il y en a un.</summary>
    public ProblemeApi? Probleme { get; } = probleme;

    /// <summary>Code affiché à l'employé : 503 quand l'API ne répond pas.</summary>
    public int CodeAffiche => Statut is null ? 503 : (int)Statut;

    public bool EstIndisponible => Statut is null || (int)Statut.Value >= 500;

    /// <summary>Refus d'une règle métier (403 ou 422) : le détail de l'API s'affiche tel quel à l'employé.</summary>
    public bool EstRefusMetier => Statut is HttpStatusCode.Forbidden or HttpStatusCode.UnprocessableEntity;
}

/// <param name="Detail">Message en français destiné à l'employé (« Vous ne pouvez pas désactiver votre propre compte. »).</param>
/// <param name="Extensions">Champs ajoutés par l'API (« champ » = Matricule ou Login pour un doublon).</param>
public sealed record ProblemeApi(string? Titre, string? Detail, IReadOnlyDictionary<string, string> Extensions);
