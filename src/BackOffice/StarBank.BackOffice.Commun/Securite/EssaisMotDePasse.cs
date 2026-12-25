using StarBank.BackOffice.Commun.Cache;

namespace StarBank.BackOffice.Commun.Securite;

/// <summary>
/// Mots de passe incorrects saisis pour confirmer une action sensible, par employé.
/// Au <see cref="Maximum"/>-ième échec, la page appelante ferme la session (verrouillage du poste).
/// Le compteur s'efface après une saisie juste, ou au bout de <see cref="Duree"/> sans nouvel échec.
/// </summary>
public sealed class EssaisMotDePasse(CachePartage cache)
{
    public const int Maximum = 3;
    public static readonly TimeSpan Duree = TimeSpan.FromMinutes(15);
    private const string Famille = "essais-mdp";

    /// <summary>Enregistre un échec ; renvoie le nombre d'essais restants (0 : verrouiller le poste).</summary>
    public async Task<int> EchecAsync(Guid employeId) =>
        (int)Math.Max(0, Maximum - await cache.CompterAsync(Famille, employeId.ToString(), Duree));

    public Task ReussiteAsync(Guid employeId) => cache.RetirerAsync(Famille, employeId.ToString());
}
