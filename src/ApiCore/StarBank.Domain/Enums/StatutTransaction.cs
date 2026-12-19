namespace StarBank.Domain.Enums;

public enum StatutTransaction
{
    EnAttente,
    Validee,
    Rejetee,

    /// <summary>Opération du guichet exécutée sous le seuil de validation : mouvement immédiat, aucun décideur.</summary>
    Executee
}
