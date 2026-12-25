using Microsoft.Extensions.Caching.Memory;

namespace StarBank.BackOffice.Commun.Cache;

/// <summary>Cache dans la mémoire du programme : développement, tests, et secours quand Redis ne répond pas.</summary>
public sealed class MagasinMemoire(IMemoryCache memoire) : IMagasinCache
{
    private readonly Lock verrou = new();

    public Task<byte[]?> LireAsync(string cle) => Task.FromResult(memoire.Get<byte[]>(cle));

    public Task EcrireAsync(string cle, byte[] valeur, TimeSpan duree)
    {
        memoire.Set(cle, valeur, duree);
        return Task.CompletedTask;
    }

    public Task RetirerAsync(string cle)
    {
        memoire.Remove(cle);
        return Task.CompletedTask;
    }

    public Task<long> CompterAsync(string cle, TimeSpan duree)
    {
        lock (verrou)
        {
            var n = memoire.Get<long>(cle) + 1;
            memoire.Set(cle, n, duree);
            return Task.FromResult(n);
        }
    }
}
