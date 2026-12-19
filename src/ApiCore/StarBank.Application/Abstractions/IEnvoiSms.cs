namespace StarBank.Application.Abstractions;

/// <summary>
/// Envoi d'un SMS au client (code d'activation de l'accès en ligne). L'implémentation par défaut est simulée :
/// elle journalise le téléphone masqué et jamais le message. Le code n'est ni stocké ni écrit dans l'audit.
/// </summary>
public interface IEnvoiSms
{
    Task EnvoyerAsync(string telephone, string message, CancellationToken ct);
}
