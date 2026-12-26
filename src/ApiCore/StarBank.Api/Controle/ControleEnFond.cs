using StarBank.Application.Controle;

namespace StarBank.Api.Controle;

/// <summary>Lance le contrôle des soldes du jour, en dehors des requêtes. Une panne n'arrête jamais l'API.</summary>
public sealed partial class ControleEnFond(IServiceScopeFactory services, ILogger<ControleEnFond> logger) : BackgroundService
{
    /// <summary>Le service décide s'il y a un contrôle à faire : on lui demande souvent, il travaille une fois par jour.</summary>
    private static readonly TimeSpan Intervalle = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var portee = services.CreateAsyncScope();
                await portee.ServiceProvider.GetRequiredService<ControleService>().ControlerLeJourAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                ControleImpossible(e);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            await Task.Delay(Intervalle, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Contrôle des soldes impossible : nouvel essai dans dix minutes.")]
    private partial void ControleImpossible(Exception e);
}
