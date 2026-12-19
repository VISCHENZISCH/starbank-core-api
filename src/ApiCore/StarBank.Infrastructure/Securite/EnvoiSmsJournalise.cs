using Microsoft.Extensions.Logging;
using StarBank.Application.Abstractions;
using StarBank.Domain.Common;

namespace StarBank.Infrastructure.Securite;

/// <summary>
/// SMS simulé : n'écrit au journal que le téléphone masqué (jamais le message, donc jamais le code d'activation).
/// À remplacer par le fournisseur réel derrière <see cref="IEnvoiSms"/>.
/// </summary>
public sealed partial class EnvoiSmsJournalise(ILogger<EnvoiSmsJournalise> logger) : IEnvoiSms
{
    public Task EnvoyerAsync(string telephone, string message, CancellationToken ct)
    {
        SmsSimule(Texte.MasquerTelephone(telephone));
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "SMS simulé envoyé au {Telephone}.")]
    private partial void SmsSimule(string telephone);
}
