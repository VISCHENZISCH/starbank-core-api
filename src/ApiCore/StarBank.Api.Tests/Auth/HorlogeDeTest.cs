namespace StarBank.Api.Tests.Auth;

/// <summary>Horloge pilotable : part de l'heure réelle (les jetons d'accès sont validés avec l'heure système), avance à la demande.</summary>
public sealed class HorlogeDeTest : TimeProvider
{
    private TimeSpan _decalage = TimeSpan.Zero;

    public void Avancer(TimeSpan duree) => _decalage += duree;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + _decalage;
}
