using StarBank.Domain.Common;
using StarBank.Infrastructure.Securite;

namespace StarBank.Api.Tests.Auth;

/// <summary>
/// Horloge figée, avancée seulement à la demande. Elle part de midi, le jour courant de l'agence (les données sans date explicite
/// restent « d'aujourd'hui », et avancer de quelques heures ne change pas de jour, quelle que soit l'heure du lancement), au milieu d'un pas TOTP de 30 s : le code calculé par un test reste valable quand la
/// requête arrive, même si l'heure réelle change de pas entre-temps. Les jetons d'accès sont validés avec elle aussi
/// (voir UsineApi), jamais avec l'heure système.
/// </summary>
public sealed class HorlogeDeTest : TimeProvider
{
    private readonly Lock _verrou = new();
    private DateTimeOffset _maintenant = MilieuDuPas(MidiAgence());

    private static DateTimeOffset MidiAgence() =>
        new(Agence.Jour(DateTime.UtcNow).ToDateTime(new TimeOnly(12, 0)), Agence.DecalageUtc);

    /// <summary>
    /// Place l'horloge à une date choisie (au milieu de son pas TOTP), pour les tests qui dépendent du calendrier (fin de mois,
    /// 1er janvier, changement de trimestre). À appeler avant toute connexion : un jeton émis plus tard qu'elle serait « pas encore valable ».
    /// </summary>
    public void Fixer(DateTimeOffset instant)
    {
        lock (_verrou) _maintenant = MilieuDuPas(instant);
    }

    public void Avancer(TimeSpan duree)
    {
        lock (_verrou) _maintenant += duree;
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (_verrou) return _maintenant;
    }

    private static DateTimeOffset MilieuDuPas(DateTimeOffset instant) =>
        DateTimeOffset.FromUnixTimeSeconds(Totp.Pas(instant) * Totp.PasSecondes + Totp.PasSecondes / 2);
}
