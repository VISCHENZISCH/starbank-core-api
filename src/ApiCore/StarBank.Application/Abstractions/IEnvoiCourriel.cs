namespace StarBank.Application.Abstractions;

/// <summary>
/// Envoi d'un e-mail au client : code d'activation de l'accès en ligne, alerte de changement d'adresse.
/// L'implémentation par défaut est simulée : elle journalise l'adresse masquée et jamais le message.
/// Le code n'est ni stocké ni écrit dans l'audit.
/// </summary>
public interface IEnvoiCourriel
{
    Task EnvoyerAsync(string adresse, string sujet, string message, CancellationToken ct);
}
