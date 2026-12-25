namespace StarBank.Application.Abstractions;

/// <summary>
/// Remet un e-mail au serveur d'envoi. Appelé seulement par la file d'attente (<see cref="Courriels.FileCourriels"/>) :
/// un service qui veut prévenir un client ajoute un e-mail à la file.
/// </summary>
public interface IEnvoiCourriel
{
    Task EnvoyerAsync(string adresse, string sujet, string message, CancellationToken ct);
}
