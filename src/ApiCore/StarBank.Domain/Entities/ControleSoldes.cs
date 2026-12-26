namespace StarBank.Domain.Entities;

/// <summary>Trace du contrôle automatique d'un jour : combien de comptes vérifiés, combien de soldes faux.</summary>
public class ControleSoldes
{
    /// <summary>Jour de l'agence, clé : un seul contrôle automatique par jour.</summary>
    public DateOnly Jour { get; set; }

    public DateTime FaitLe { get; set; }
    public int Comptes { get; set; }
    public int SoldesFaux { get; set; }
}
