namespace StarBank.Application.Auth;

/// <summary>Secret tiré pour l'enrôlement : version chiffrée (à stocker), base32 et URI otpauth (à montrer une fois).</summary>
public record SecretGenere(byte[] Chiffre, string Base32, string Uri);

/// <summary>Second facteur TOTP (RFC 6238) : tirage et chiffrement du secret, vérification des codes.</summary>
public interface ISecondFacteurService
{
    SecretGenere NouveauSecret(string login);

    /// <summary>
    /// Pas de temps du code accepté, ou null s'il est faux ou déjà utilisé
    /// (un pas inférieur ou égal à <paramref name="dernierPas"/> est refusé).
    /// </summary>
    long? Verifier(byte[] secretChiffre, string code, long? dernierPas);

    /// <summary>Secret en clair (outils de test, jamais journalisé).</summary>
    byte[]? Dechiffrer(byte[] secretChiffre);
}
