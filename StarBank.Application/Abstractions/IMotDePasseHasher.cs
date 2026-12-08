namespace StarBank.Application.Abstractions;

public interface IMotDePasseHasher
{
    string Hasher(string motDePasse);

    /// <summary>
    /// Vérifie un mot de passe. Avec <paramref name="hash"/> null (login inconnu), effectue quand même
    /// un calcul de même coût et renvoie false : la durée ne révèle pas si le login existe.
    /// </summary>
    bool Verifier(string? hash, string motDePasse);
}
