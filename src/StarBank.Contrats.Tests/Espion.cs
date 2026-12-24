using System.Reflection;

namespace StarBank.Contrats.Tests;

/// <summary>
/// Enveloppe un client du back-office et note les méthodes appelées : un test de contrat échoue si l'interface gagne une
/// méthode que personne n'a essayée contre la vraie API.
/// </summary>
public class Espion<T> : DispatchProxy where T : class
{
    private T _cible = null!;
    private readonly HashSet<string> _appelees = [];

    public static (T Api, Espion<T> Espion) Autour(T cible)
    {
        var api = Create<T, Espion<T>>();
        var espion = (Espion<T>)(object)api;
        espion._cible = cible;
        return (api, espion);
    }

    protected override object? Invoke(MethodInfo? methode, object?[]? arguments)
    {
        _appelees.Add(methode!.Name);
        return methode.Invoke(_cible, arguments);
    }

    public void ToutAEteAppele() =>
        Assert.Empty(typeof(T).GetMethods().Where(m => m.IsAbstract).Select(m => m.Name).Except(_appelees));
}
