using StarBank.Application.Courriels;

namespace StarBank.Api.Courriels;

/// <summary>Vide la file d'attente des e-mails toutes les 5 secondes, en dehors des requêtes. Une panne n'arrête jamais l'API.</summary>
public sealed partial class EnvoiCourrielsEnFond(IServiceScopeFactory services, ILogger<EnvoiCourrielsEnFond> logger) : BackgroundService
{
    public static readonly TimeSpan Intervalle = TimeSpan.FromSeconds(5);

    /// <summary>Après une erreur (base arrêtée, migration pas encore passée) : laisser le temps de réparer, sans remplir le journal.</summary>
    private static readonly TimeSpan PauseApresErreur = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var pause = Intervalle;
            try
            {
                await using var portee = services.CreateAsyncScope();
                await portee.ServiceProvider.GetRequiredService<FileCourriels>().EnvoyerEnAttenteAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                FileInaccessible(e);
                pause = PauseApresErreur;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            await Task.Delay(pause, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "File d'attente des e-mails inaccessible : nouvel essai dans une minute.")]
    private partial void FileInaccessible(Exception e);
}
