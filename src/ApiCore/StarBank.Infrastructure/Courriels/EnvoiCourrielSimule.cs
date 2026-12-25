using Microsoft.Extensions.Logging;
using StarBank.Application.Abstractions;
using StarBank.Domain.Common;

namespace StarBank.Infrastructure.Courriels;

/// <summary>
/// Envoi simulé (Courriel:Simulation) : rien ne part. N'écrit au journal que l'adresse masquée et le sujet, jamais le
/// message, donc jamais le code d'activation.
/// </summary>
public sealed partial class EnvoiCourrielSimule(ILogger<EnvoiCourrielSimule> logger) : IEnvoiCourriel
{
    public Task EnvoyerAsync(string adresse, string sujet, string message, CancellationToken ct)
    {
        CourrielSimule(Texte.MasquerCourriel(adresse), sujet);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail simulé pour {Adresse} : {Sujet}.")]
    private partial void CourrielSimule(string adresse, string sujet);
}
