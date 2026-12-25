using Microsoft.Extensions.Options;
using StackExchange.Redis;
using StarBank.BackOffice.Commun.Cache;

namespace StarBank.BackOffice.Cache;

/// <summary>
/// Cache dans Redis. Quand Redis ne répond pas, la mémoire du programme prend le relais : une connexion commencée est
/// peut-être à refaire, mais personne n'est bloqué. Le journal note la panne et le retour, une fois chacun.
/// </summary>
public sealed partial class MagasinRedis(IOptions<RedisOptions> options, MagasinMemoire secours, ILogger<MagasinRedis> journal)
    : IMagasinCache, IAsyncDisposable
{
    private readonly Lazy<Task<ConnectionMultiplexer>> liaison = new(() => ConnectionMultiplexer.ConnectAsync(options.Value.Connexion()));

    /// <summary>0 : pas encore utilisé ; 1 : Redis répond ; 2 : en panne.</summary>
    private int etat;

    public async Task<byte[]?> LireAsync(string cle) =>
        // Absent de Redis : peut-être écrit dans la mémoire pendant une panne.
        await EssayerAsync(async db => (byte[]?)await db.StringGetAsync(cle), () => Task.FromResult<byte[]?>(null))
        ?? await secours.LireAsync(cle);

    public Task EcrireAsync(string cle, byte[] valeur, TimeSpan duree) =>
        EssayerAsync(async db => await db.StringSetAsync(cle, valeur, duree), async () => { await secours.EcrireAsync(cle, valeur, duree); return true; });

    public async Task RetirerAsync(string cle)
    {
        await secours.RetirerAsync(cle);
        await EssayerAsync(async db => await db.KeyDeleteAsync(cle), () => Task.FromResult(false));
    }

    public Task<long> CompterAsync(string cle, TimeSpan duree) =>
        EssayerAsync(async db =>
        {
            var transaction = db.CreateTransaction();
            var total = transaction.StringIncrementAsync(cle);
            _ = transaction.KeyExpireAsync(cle, duree);
            await transaction.ExecuteAsync();
            return await total;
        }, () => secours.CompterAsync(cle, duree));

    /// <summary>Redis répond, avec le bon mot de passe.</summary>
    public async Task<bool> RepondAsync()
    {
        try
        {
            await (await liaison.Value).GetDatabase().PingAsync();
            return true;
        }
        catch (Exception e) when (EstPanne(e))
        {
            return false;
        }
    }

    private async Task<T> EssayerAsync<T>(Func<IDatabase, Task<T>> action, Func<Task<T>> sinon)
    {
        try
        {
            var resultat = await action((await liaison.Value).GetDatabase());
            if (Interlocked.Exchange(ref etat, 1) != 1) Utilise();
            return resultat;
        }
        catch (Exception e) when (EstPanne(e))
        {
            // Le type seulement : le message de la bibliothèque cite la clé et l'état interne du client.
            if (Interlocked.Exchange(ref etat, 2) != 2) Panne(e.GetType().Name);
            return await sinon();
        }
    }

    private static bool EstPanne(Exception e) => e is RedisException or TimeoutException or OperationCanceledException;

    public async ValueTask DisposeAsync()
    {
        if (liaison.IsValueCreated) await (await liaison.Value).DisposeAsync();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cache : Redis répond.")]
    private partial void Utilise();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cache : Redis ne répond pas ({Cause}), la mémoire du back-office prend le relais.")]
    private partial void Panne(string cause);
}
