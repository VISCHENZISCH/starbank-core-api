using System.Reflection;
using StarBank.BackOffice.Commun.Modules;

namespace StarBank.BackOffice.Modules;

/// <summary>
/// Trouve les modules au démarrage : chaque assembly StarBank.BackOffice.*.dll du dossier
/// de l'application est chargée, et chaque type concret qui implémente IModuleBackOffice est instancié.
/// </summary>
public static class DecouverteModules
{
    public static IReadOnlyList<IModuleBackOffice> Charger(string? dossier = null)
    {
        dossier ??= AppContext.BaseDirectory;
        var assemblies = Directory.GetFiles(dossier, "StarBank.BackOffice.*.dll")
            .Where(f => !Path.GetFileName(f).Contains(".Tests", StringComparison.OrdinalIgnoreCase))
            .Select(f => Assembly.Load(AssemblyName.GetAssemblyName(f)));
        return Depuis(assemblies);
    }

    public static IReadOnlyList<IModuleBackOffice> Depuis(IEnumerable<Assembly> assemblies)
    {
        var modules = assemblies
            .SelectMany(a => a.GetExportedTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IModuleBackOffice).IsAssignableFrom(t))
            .Select(t => (IModuleBackOffice)Activator.CreateInstance(t)!)
            .OrderBy(m => m.Ordre)
            .ToList();

        var doublon = modules.GroupBy(m => m.Nom, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (doublon is not null)
            throw new InvalidOperationException($"Deux modules portent le nom « {doublon.Key} ».");
        return modules;
    }
}

/// <summary>Liste des modules découverts, injectable.</summary>
public sealed class CatalogueModules(IReadOnlyList<IModuleBackOffice> modules)
{
    public IReadOnlyList<IModuleBackOffice> Modules { get; } = modules;

    public IModuleBackOffice? ParNom(string? nom) =>
        nom is null ? null : Modules.FirstOrDefault(m => string.Equals(m.Nom, nom, StringComparison.OrdinalIgnoreCase));
}
