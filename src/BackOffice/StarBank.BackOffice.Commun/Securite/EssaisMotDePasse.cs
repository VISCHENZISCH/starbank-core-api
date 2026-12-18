using Microsoft.Extensions.Caching.Memory;

namespace StarBank.BackOffice.Commun.Securite;

/// <summary>
/// Mots de passe incorrects saisis pour confirmer une action sensible, par employé.
/// Au <see cref="Maximum"/>-ième échec, la page appelante ferme la session (verrouillage du poste).
/// Le compteur s'efface après une saisie juste, ou au bout de <see cref="Duree"/> sans nouvel échec.
/// </summary>
public sealed class EssaisMotDePasse(IMemoryCache cache)
{
    public const int Maximum = 3;
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(15);

    private static string Cle(Guid employeId) => "sb:essais-mdp:" + employeId;

    /// <summary>Enregistre un échec ; renvoie le nombre d'essais restants (0 : verrouiller le poste).</summary>
    public int Echec(Guid employeId)
    {
        lock (cache)
        {
            var n = (cache.TryGetValue(Cle(employeId), out int deja) ? deja : 0) + 1;
            cache.Set(Cle(employeId), n, new MemoryCacheEntryOptions { SlidingExpiration = Duree });
            return Math.Max(0, Maximum - n);
        }
    }

    public void Reussite(Guid employeId) => cache.Remove(Cle(employeId));
}
