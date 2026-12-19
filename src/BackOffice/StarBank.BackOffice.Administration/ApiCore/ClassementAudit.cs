namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Le libellé et le caractère « sensible » d'une entrée d'audit sont classés par l'API Core et lus tels quels
/// (<see cref="EntreeAudit.Libelle"/>, <see cref="EntreeAudit.Sensible"/>). Reste ici la famille « refus », qui colore la pastille.
/// </summary>
public static class ClassementAudit
{
    /// <summary>4xx ou 5xx.</summary>
    public static bool EstRefus(EntreeAudit e) => e.Resultat.Length == 3 && e.Resultat[0] is '4' or '5';
}
