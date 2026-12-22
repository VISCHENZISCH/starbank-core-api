using Microsoft.Extensions.Logging;
using StarBank.Application.Abstractions;
using StarBank.Domain.Common;

namespace StarBank.Infrastructure.Securite;

/// <summary>
/// E-mail simulé : n'écrit au journal que l'adresse masquée et le sujet (jamais le message, donc jamais le code d'activation).
/// À remplacer par un vrai serveur d'envoi (SMTP) derrière <see cref="IEnvoiCourriel"/>.
/// </summary>
public sealed partial class EnvoiCourrielJournalise(ILogger<EnvoiCourrielJournalise> logger) : IEnvoiCourriel
{
    public Task EnvoyerAsync(string adresse, string sujet, string message, CancellationToken ct)
    {
        CourrielSimule(Texte.MasquerCourriel(adresse), sujet);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail simulé envoyé à {Adresse} : {Sujet}.")]
    private partial void CourrielSimule(string adresse, string sujet);
}
