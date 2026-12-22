using System.Globalization;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Comptabilite.ApiCore;

namespace StarBank.BackOffice.Comptabilite.Transactions;

/// <param name="Beneficiaire">« Vers CPT-… · Titulaire » pour un virement ; null sinon.</param>
/// <param name="Libelle">« Libellé : … » ; null sans libellé.</param>
/// <param name="MotifSaisie">« Motif de saisie : « … » » ; null sans motif.</param>
public sealed record LigneTransactionVue(
    Guid Id, string Reference, string Compte, string Client, string Operation, string Montant, string Saisie,
    string UrlValider, string UrlRejeter, string? Beneficiaire = null, string? Libelle = null, string? MotifSaisie = null);

/// <summary>Libellés de la fenêtre de décision, selon la décision choisie (Action-sensible.dc.html).</summary>
public sealed record FenetreDecisionVue(
    LigneTransactionVue Ligne,
    DecisionTransaction Decision,
    string Code,
    string Titre,
    string AideMotif,
    string Confirmation,
    string Bouton,
    string UrlValider,
    string UrlRejeter);

/// <summary>Écran « Transactions en attente », déjà mis en forme : la vue ne calcule rien.</summary>
public static class VueTransactionsEnAttente
{
    public const string Url = "/Comptabilite/TransactionsEnAttente";
    public const int MotifMin = 20;
    public const int MotifMax = 500;

    public static string SurTitre(int n) => $"Validation · {n} en attente";

    public static string CodeDecision(DecisionTransaction d) => d == DecisionTransaction.Rejeter ? "rejeter" : "valider";

    /// <summary>« valider » / « rejeter » → décision ; toute autre valeur : aucune.</summary>
    public static DecisionTransaction? LireDecision(string? code) => code switch
    {
        "valider" => DecisionTransaction.Valider,
        "rejeter" => DecisionTransaction.Rejeter,
        _ => null
    };

    public static string Adresse(Guid transaction, DecisionTransaction decision) =>
        $"{Url}?transaction={transaction}&decision={CodeDecision(decision)}";

    public static LigneTransactionVue Ligne(TransactionEnAttente t) => new(
        t.Id, t.Reference, t.Compte, t.Client, t.Operation, Format.Francs(t.Montant),
        $"Saisie par {t.SaisiePar} · {Format.EnAgence(t.SaisieLe).ToString("HH\\:mm", CultureInfo.InvariantCulture)}",
        Adresse(t.Id, DecisionTransaction.Valider), Adresse(t.Id, DecisionTransaction.Rejeter), Beneficiaire(t),
        string.IsNullOrWhiteSpace(t.Libelle) ? null : $"Libellé : {t.Libelle}",
        string.IsNullOrWhiteSpace(t.MotifSaisie) ? null : $"Motif de saisie : « {t.MotifSaisie} »");

    /// <summary>Le bénéficiaire d'un virement, pour que le comptable sache où va l'argent avant de valider.</summary>
    public static string? Beneficiaire(TransactionEnAttente t) => t.CompteDestination switch
    {
        null or "" => null,
        var compte when string.IsNullOrWhiteSpace(t.ClientDestination) => $"Vers {compte}",
        var compte => $"Vers {compte} · {t.ClientDestination}",
    };

    public static FenetreDecisionVue Fenetre(LigneTransactionVue l, DecisionTransaction d)
    {
        var rejet = d == DecisionTransaction.Rejeter;
        return new FenetreDecisionVue(l, d, CodeDecision(d),
            rejet ? "Rejeter la transaction" : "Valider la transaction",
            rejet ? "Le motif est envoyé au conseiller qui a saisi l'opération." : "Le motif accompagne la validation dans le journal d'audit.",
            rejet ? "J'ai prévenu le client, ou il le sera par son conseiller" : "J'ai vérifié les pièces justificatives",
            rejet ? "Rejeter définitivement" : "Valider la transaction",
            l.UrlValider, l.UrlRejeter);
    }

    /// <summary>Notification après une décision.</summary>
    public static string Toast(string reference, DecisionTransaction d) =>
        $"{reference} {(d == DecisionTransaction.Rejeter ? "rejetée" : "validée")} · motif enregistré dans le journal d'audit";

    public static string EssaisRestants(int n) => n switch
    {
        1 => "Mot de passe incorrect. 1 essai restant avant le verrouillage du poste.",
        _ => $"Mot de passe incorrect. {n} essais restants avant le verrouillage du poste."
    };
}
