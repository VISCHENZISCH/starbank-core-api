namespace StarBank.BackOffice.Commun.Cache;

/// <summary>Où le cache range ses données : Redis, ou la mémoire du programme. Ne voit que des octets déjà chiffrés.</summary>
public interface IMagasinCache
{
    Task<byte[]?> LireAsync(string cle);
    Task EcrireAsync(string cle, byte[] valeur, TimeSpan duree);
    Task RetirerAsync(string cle);

    /// <summary>Ajoute 1 en une seule opération, même si deux requêtes arrivent ensemble ; la durée repart à chaque appel.</summary>
    Task<long> CompterAsync(string cle, TimeSpan duree);
}
