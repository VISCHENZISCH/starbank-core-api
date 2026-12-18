namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>
/// Libellé lisible et caractère « sensible » d'une entrée d'audit, déduits de la méthode et de la route
/// (l'API Core n'enregistre que « POST api/transactions/{id:guid}/valider » et le code HTTP).
/// Sensible : une décision irréversible ou un acte de sécurité, ou un refus (401 à la connexion, 403, 429).
/// </summary>
public static class ClassementAudit
{
    private static readonly (string Action, string Libelle, bool Sensible)[] Routes =
    [
        ("POST api/auth/connexion", "Connexion", false),
        ("POST api/auth/second-facteur", "Second facteur", false),
        ("POST api/auth/deconnexion", "Déconnexion", false),
        ("POST api/transactions", "Saisie d'une opération", false),
        ("POST api/transactions/{id:guid}/valider", "Validation d'une transaction", true),
        ("POST api/transactions/{id:guid}/rejeter", "Rejet d'une transaction", true),
        ("GET api/transactions/{id:guid}", "Consultation d'une transaction", false),
        ("POST api/comptes", "Ouverture d'un compte", false),
        ("POST api/comptes/{id:guid}/bloquer", "Blocage d'un compte", true),
        ("POST api/comptes/{id:guid}/debloquer", "Déblocage d'un compte", true),
        ("GET api/comptes/{id:guid}/transactions", "Consultation des opérations d'un compte", false),
        ("POST api/clients", "Création d'un client", false),
        ("GET api/clients/{id:guid}", "Consultation d'une fiche client", false),
        ("POST api/employes", "Création d'un employé", true),
        ("POST api/employes/{id:guid}/desactiver", "Désactivation d'un employé", true),
        ("GET api/admin/statistiques", "Statistiques d'administration", false),
        ("GET api/admin/audit/export", "Export du journal d'audit", true),
        ("POST api/admin/employes/{id:guid}/revoquer-sessions", "Révocation des sessions d'un employé", true),
        ("GET api/audit", "Consultation du journal d'audit", false),
    ];

    public static string Libelle(EntreeAudit e) =>
        Routes.FirstOrDefault(r => r.Action == e.Action).Libelle ?? e.Action;

    /// <summary>4xx ou 5xx.</summary>
    public static bool EstRefus(EntreeAudit e) => e.Resultat.Length == 3 && e.Resultat[0] is '4' or '5';

    public static bool EstSensible(EntreeAudit e) =>
        Routes.FirstOrDefault(r => r.Action == e.Action).Sensible
        || e.Resultat is "403" or "429"
        || (e.Resultat == "401" && e.Action == "POST api/auth/connexion");
}
