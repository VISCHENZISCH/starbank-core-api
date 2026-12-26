using StarBank.Application.Portail;

namespace StarBank.Api.Portail;

/// <summary>
/// Lance CoreSync toutes les 10 secondes, en dehors des requêtes : c'est aussi le délai maximal d'un gel d'accès au portail.
/// Les trois étapes sont indépendantes : une panne de l'une n'empêche pas les autres, et jamais l'API de travailler.
/// </summary>
public sealed partial class CoreSyncEnFond(IServiceScopeFactory services, ILogger<CoreSyncEnFond> logger) : BackgroundService
{
    public static readonly TimeSpan Intervalle = TimeSpan.FromSeconds(10);

    /// <summary>Après une erreur (db-portail arrêtée, migration pas encore passée) : laisser le temps de réparer, sans remplir le journal.</summary>
    private static readonly TimeSpan PauseApresErreur = TimeSpan.FromMinutes(1);

    private static readonly (string Nom, Func<CoreSync, CancellationToken, Task> Faire)[] Etapes =
    [
        ("copie des comptes", (s, ct) => s.PousserAsync(ct)),
        ("relevé des connexions", (s, ct) => s.ReleverConnexionsAsync(ct)),
        ("relevé des demandes d'ouverture", (s, ct) => s.ReleverDemandesAsync(ct))
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enPanne = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            var echecs = 0;
            foreach (var (nom, faire) in Etapes)
            {
                try
                {
                    await using var portee = services.CreateAsyncScope();
                    await faire(portee.ServiceProvider.GetRequiredService<CoreSync>(), stoppingToken);
                }
                catch (Exception e) when (!stoppingToken.IsCancellationRequested)
                {
                    echecs++;
                    EtapeManquee(nom, e);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
            if (enPanne && echecs == 0) Retablie();
            enPanne = echecs > 0;
            await Task.Delay(enPanne ? PauseApresErreur : Intervalle, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Espace client, {Etape} impossible : nouvel essai dans une minute.")]
    private partial void EtapeManquee(string etape, Exception e);

    [LoggerMessage(Level = LogLevel.Information, Message = "Espace client : liaison avec db-portail rétablie.")]
    private partial void Retablie();
}
