using Microsoft.Extensions.DependencyInjection;

namespace StarBank.BackOffice.Commun.Modules;

/// <summary>
/// Règle qu'un module applique lui-même dans ses écrans (seuil du guichet, montants…), déclarée par ce module à
/// l'enregistrement de ses services. L'écran « Paramètres » de l'Administration les liste sans dépendre des autres modules,
/// et les compare à celles de l'API Core qui portent la même clé.
/// </summary>
/// <param name="Cle">Même clé que l'API Core quand la règle double la sienne (« Guichet:SeuilValidation »).</param>
/// <param name="Valeur">Texte invariant (« 1000000 », « true »).</param>
/// <param name="Source">Modifiable dans la configuration, ou constante du code.</param>
public sealed record ReglageBackOffice(string Categorie, string Cle, string Libelle, string Valeur, string Description, SourceParametre Source);

/// <summary>D'où vient un réglage : une section de configuration (modifiable sans recompiler) ou une constante du code.</summary>
public enum SourceParametre
{
    Configuration,
    Code,
}

public static class EnregistrementReglages
{
    public static IServiceCollection DeclarerReglage(this IServiceCollection services, ReglageBackOffice reglage)
    {
        services.AddSingleton(reglage);
        return services;
    }
}
