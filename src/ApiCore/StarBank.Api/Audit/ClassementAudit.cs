namespace StarBank.Api.Audit;

/// <summary>
/// Libellé lisible et caractère « sensible » d'une entrée du journal d'audit, classés par l'API à partir de l'action
/// (« METHODE route », telle que l'inscrit AuditMiddleware). Une route absente de la table garde son action comme libellé.
/// Sensible : une décision irréversible, un acte de sécurité ou d'habilitation, un export ; et, quel que soit
/// l'appel, tout résultat 403 ou 429 et tout 401 sur la connexion ou sur le second facteur.
/// </summary>
public static class ClassementAudit
{
    public const string ActionConnexion = "POST api/auth/connexion";
    public const string ActionSecondFacteur = "POST api/auth/second-facteur";

    private static readonly Dictionary<string, (string Libelle, bool Sensible)> Routes = new()
    {
        // Authentification
        [ActionConnexion] = ("Connexion", false),
        [ActionSecondFacteur] = ("Second facteur (code et enrôlement)", false),
        ["POST api/auth/deconnexion"] = ("Déconnexion", false),
        ["POST api/auth/verification"] = ("Vérification du mot de passe", false),
        ["GET api/auth/moi"] = ("Consultation de son profil", false),
        ["POST api/auth/mot-de-passe"] = ("Changement de mot de passe", true),
        ["POST api/auth/choix-mot-de-passe"] = ("Mot de passe choisi avec un lien", true),

        // Employés et RH
        ["GET api/employes"] = ("Liste des employés", false),
        ["GET api/employes/{id:guid}"] = ("Consultation d'un employé", false),
        ["GET api/employes/{id:guid}/journal"] = ("Consultation du journal d'un employé", false),
        ["POST api/employes"] = ("Création d'un employé", true),
        ["POST api/employes/{id:guid}/desactiver"] = ("Désactivation d'un employé", true),
        ["POST api/employes/{id:guid}/reactiver"] = ("Réactivation d'un employé", true),
        ["PUT api/employes/{id:guid}/role"] = ("Changement de rôle d'un employé", true),
        ["POST api/employes/{id:guid}/reinitialiser-mot-de-passe"] = ("Réinitialisation du mot de passe d'un employé", true),
        ["POST api/employes/{id:guid}/lien-mot-de-passe"] = ("Envoi d'un lien de mot de passe à un employé", true),
        ["PUT api/employes/{id:guid}/courriel"] = ("Modification de l'e-mail d'un employé", true),
        ["POST api/employes/{id:guid}/reinitialiser-second-facteur"] = ("Réinitialisation du second facteur d'un employé", true),

        // Images des employés
        ["GET api/avatars"] = ("Lecture des images des employés", false),
        ["GET api/avatars/{employeId:guid}/photo"] = ("Lecture de la photo d'un employé", false),
        ["PUT api/avatars/moi/dessin"] = ("Choix de son avatar", false),
        ["PUT api/avatars/moi/photo"] = ("Envoi de sa photo", false),

        // Clients et comptes
        ["GET api/clients"] = ("Liste des clients", false),
        ["GET api/clients/{id:guid}"] = ("Consultation d'une fiche client", false),
        ["POST api/clients"] = ("Création d'un client", false),
        ["PUT api/clients/{id:guid}"] = ("Modification d'un client", true),
        ["PUT api/clients/{id:guid}/piece"] = ("Enregistrement de la pièce d'un client", true),
        ["GET api/comptes/{id:guid}"] = ("Consultation d'un compte", false),
        ["POST api/comptes"] = ("Ouverture d'un compte", false),
        ["POST api/comptes/{id:guid}/bloquer"] = ("Blocage d'un compte", true),
        ["POST api/comptes/{id:guid}/debloquer"] = ("Déblocage d'un compte", true),
        ["GET api/comptes/{id:guid}/transactions"] = ("Consultation des opérations d'un compte", false),

        // Transactions et comptabilité
        ["GET api/transactions/{id:guid}"] = ("Consultation d'une transaction", false),
        ["GET api/transactions/en-attente"] = ("Liste des transactions en attente", false),
        ["GET api/transactions/decisions"] = ("Historique des décisions", false),
        ["GET api/transactions/executees"] = ("Opérations exécutées du guichet", false),
        ["GET api/transactions/{id:guid}/decision"] = ("Consultation d'une décision", false),
        ["POST api/transactions"] = ("Saisie d'une opération", false),
        ["POST api/transactions/{id:guid}/valider"] = ("Validation d'une transaction", true),
        ["POST api/transactions/{id:guid}/rejeter"] = ("Rejet d'une transaction", true),

        // Contrôle interne
        ["GET api/controle"] = ("Consultation du contrôle interne", false),
        ["GET api/controle/nombre"] = ("Nombre de points à contrôler", false),
        ["POST api/controle/caisses/{id:guid}/cloture"] = ("Clôture de la caisse d'un guichetier absent", true),
        ["POST api/controle/caisses/{id:guid}/explication"] = ("Explication d'un écart de caisse", true),

        // Guichet
        ["GET api/guichet/caisse"] = ("Consultation de la caisse", false),
        ["POST api/guichet/caisse/ouvrir"] = ("Ouverture de la caisse", false),
        ["POST api/guichet/caisse/cloturer"] = ("Clôture de la caisse", true),
        ["GET api/guichet/comptes"] = ("Recherche d'un compte au guichet", false),
        ["GET api/guichet/comptes/{numero}"] = ("Consultation d'un compte au guichet", false),
        ["POST api/guichet/operations"] = ("Opération de guichet", false),

        // Conseil : portefeuille, fiches, comptes et accès en ligne
        ["GET api/conseillers/{id:guid}/clients"] = ("Consultation du portefeuille clients", false),
        ["GET api/conseillers/{id:guid}/clients/{clientId:guid}"] = ("Consultation de la fiche d'un client", false),
        ["GET api/conseillers/{id:guid}/comptes"] = ("Consultation des comptes du portefeuille", false),
        ["GET api/conseillers/{id:guid}/comptes/{numero}"] = ("Consultation d'un compte du portefeuille", false),
        ["GET api/conseillers/{id:guid}/acces-en-ligne"] = ("Consultation des accès en ligne du portefeuille", false),
        ["GET api/conseillers/{id:guid}/demandes-acces/nombre"] = ("Nombre de demandes d'accès en ligne en attente", false),
        ["GET api/conseillers/{id:guid}/tableau-de-bord"] = ("Consultation du tableau de bord du conseiller", false),
        ["PUT api/clients/{id:guid}/coordonnees"] = ("Modification des coordonnées d'un client", true),
        ["POST api/clients/{id:guid}/acces-en-ligne/gel"] = ("Gel de l'accès en ligne d'un client", true),
        ["POST api/clients/{id:guid}/acces-en-ligne/reactivation"] = ("Réactivation de l'accès en ligne d'un client", true),
        ["POST api/clients/{id:guid}/acces-en-ligne/nouveau-code"] = ("Envoi d'un nouveau code d'accès en ligne", true),
        ["POST api/clients/{id:guid}/demandes-acces"] = ("Demande d'accès en ligne saisie en agence", false),
        ["POST api/demandes-acces/{id:guid}/activation"] = ("Activation d'un accès en ligne", true),
        ["POST api/demandes-acces/{id:guid}/refus"] = ("Refus d'une demande d'accès en ligne", true),

        // Demandes d'ouverture de compte venues du site
        ["GET api/ouvertures"] = ("Liste des demandes d'ouverture de compte", false),
        ["GET api/ouvertures/nombre"] = ("Nombre de demandes d'ouverture en attente", false),
        ["GET api/ouvertures/{id:guid}"] = ("Consultation d'une demande d'ouverture", false),
        ["POST api/ouvertures/{id:guid}/refus"] = ("Refus d'une demande d'ouverture de compte", true),

        // Administration et audit
        ["GET api/admin/statistiques"] = ("Statistiques d'administration", false),
        ["GET api/admin/transactions"] = ("Recherche des transactions (administration)", false),
        ["GET api/admin/comptes"] = ("Recherche des comptes (administration)", false),
        ["GET api/admin/securite/echecs-connexion"] = ("Consultation des échecs de connexion", false),
        ["GET api/admin/securite/connexions"] = ("Consultation des connexions des employés", false),
        ["POST api/admin/employes/{id:guid}/revoquer-sessions"] = ("Révocation des sessions d'un employé", true),
        ["GET api/admin/sessions"] = ("Liste des sessions ouvertes", false),
        ["POST api/admin/sessions/{id:guid}/fermer"] = ("Fermeture d'une session", true),
        ["GET api/admin/portefeuilles"] = ("Consultation de la répartition des clients", false),
        ["POST api/admin/portefeuilles/transfert"] = ("Transfert des clients d'un conseiller à un autre", true),
        ["GET api/admin/parametres"] = ("Consultation des paramètres", false),
        ["GET api/admin/audit/export"] = ("Export du journal d'audit", true),
        ["POST api/admin/audit/export/verifier"] = ("Vérification d'un export du journal", false),
        ["GET api/audit"] = ("Consultation du journal d'audit", false),
    };

    public static string Libelle(string action) =>
        Routes.TryGetValue(action, out var r) ? r.Libelle : action;

    public static bool Sensible(string action, string resultat) =>
        (Routes.TryGetValue(action, out var r) && r.Sensible)
        || resultat is "403" or "429"
        || (resultat == "401" && action is (ActionConnexion or ActionSecondFacteur));

    /// <summary>Action de la table, pour les tests et le contrôle de couverture des routes.</summary>
    public static bool Connue(string action) => Routes.ContainsKey(action);

    /// <summary>Actions classées sensibles par leur seule route (hors résultat) : utile à la migration des lignes existantes.</summary>
    public static IEnumerable<string> ActionsSensibles => Routes.Where(r => r.Value.Sensible).Select(r => r.Key);
}
