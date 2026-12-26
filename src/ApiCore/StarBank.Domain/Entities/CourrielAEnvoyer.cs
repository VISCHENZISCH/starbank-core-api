using StarBank.Domain.Enums;

namespace StarBank.Domain.Entities;

/// <summary>
/// E-mail en file d'attente, enregistré avec l'opération qui le demande et envoyé ensuite. La ligne ne contient aucun
/// secret : un code ou un lien est tiré au moment de l'envoi. L'adresse est effacée dès que l'e-mail est terminé.
/// </summary>
public class CourrielAEnvoyer
{
    /// <summary>
    /// Attente après chaque essai manqué : environ 22 heures en tout. La plus courte dépasse le délai maximal d'un envoi :
    /// un e-mail en cours d'envoi n'est donc jamais repris une seconde fois.
    /// </summary>
    private static readonly TimeSpan[] Attentes =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1),
        TimeSpan.FromHours(3), TimeSpan.FromHours(6), TimeSpan.FromHours(12)
    ];

    public static int EssaisMax => Attentes.Length + 1;

    public Guid Id { get; set; } = Guid.NewGuid();
    public TypeCourriel Type { get; set; }

    /// <summary>Destinataire : un client ou un employé, jamais les deux ; aucun des deux pour le refus d'une demande d'ouverture.</summary>
    public Guid? ClientId { get; set; }
    public Client? Client { get; set; }
    public Guid? EmployeId { get; set; }
    public Employe? Employe { get; set; }

    /// <summary>Adresse au moment de la demande ; nulle une fois l'e-mail envoyé ou abandonné.</summary>
    public string? Adresse { get; set; }

    public DateTime CreeLe { get; set; }
    public StatutCourriel Statut { get; private set; } = StatutCourriel.EnAttente;
    public int Essais { get; private set; }
    public DateTime ProchainEssaiLe { get; set; }
    public DateTime? TermineLe { get; private set; }

    /// <summary>Cause du dernier échec ou de l'abandon ; jamais une adresse ni un code.</summary>
    public string? Cause { get; private set; }

    public bool DernierEssaiFait => Essais >= EssaisMax;

    /// <summary>À enregistrer avant l'envoi : si l'API s'arrête pendant l'envoi, l'e-mail est repris à l'essai suivant.</summary>
    public void CommencerEssai(DateTime maintenant)
    {
        ProchainEssaiLe = maintenant + Attentes[Math.Min(Essais, Attentes.Length - 1)];
        Essais++;
    }

    public void NoterEchec(string cause, DateTime maintenant)
    {
        if (DernierEssaiFait) Abandonner(cause, maintenant);
        else Cause = cause;
    }

    public void MarquerEnvoye(DateTime maintenant)
    {
        Cause = null;
        Terminer(StatutCourriel.Envoye, maintenant);
    }

    public void Abandonner(string cause, DateTime maintenant)
    {
        Cause = cause;
        Terminer(StatutCourriel.Abandonne, maintenant);
    }

    private void Terminer(StatutCourriel statut, DateTime maintenant)
    {
        Statut = statut;
        TermineLe = maintenant;
        Adresse = null;
    }
}
