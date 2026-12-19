namespace StarBank.Application.Common;

/// <summary>
/// Action sans effet ou déjà faite (→ 409) : l'extension « code » distingue les cas (AccesDejaGele, DemandeDejaTraitee…)
/// et <see cref="Extensions"/> porte des valeurs simples complémentaires (par exemple le client déjà existant d'un doublon).
/// </summary>
public class ConflitMetierException(string code, string message, IReadOnlyDictionary<string, string>? extensions = null) : Exception(message)
{
    public string Code { get; } = code;
    public IReadOnlyDictionary<string, string> Extensions { get; } = extensions ?? new Dictionary<string, string>();
}
