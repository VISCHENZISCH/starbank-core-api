using System.Globalization;
using Microsoft.Extensions.Options;
using StarBank.Api.Securite;
using StarBank.Application.Administration;
using StarBank.Application.Audit;
using StarBank.Application.Auth;
using StarBank.Application.Comptes;
using StarBank.Application.Conseil;
using StarBank.Application.Employes;
using StarBank.Application.Guichet;
using StarBank.Application.Sessions;
using StarBank.Domain.Entities;
using StarBank.Infrastructure.Courriels;
using StarBank.Infrastructure.Securite;

namespace StarBank.Api.Administration;

/// <summary>
/// Les réglages que l'API applique réellement, lus depuis ses options et ses règles fixes.
/// Source Configuration : valeur lue d'une section d'options (clé de configuration) ; source Code : constante du code,
/// dont la clé porte le préfixe « Code: ». Jamais une clé ni un secret : les clés JWT, du second facteur et des pièces n'y figurent pas.
/// </summary>
public class CatalogueParametres(
    IOptions<GuichetOptions> guichet,
    IOptions<JwtOptions> jwt,
    IOptions<SecondFacteurOptions> secondFacteur,
    IOptions<ForwardedHeadersOptions> reseau,
    IOptions<CourrielOptions> courriel,
    IOptions<BackOfficeOptions> backOffice)
{
    /// <summary>Préfixe des clés de constantes du code : elles ne ressemblent ainsi pas à une clé de configuration.</summary>
    public const string PrefixeCode = "Code:";

    private const string CatGuichet = "Guichet";
    private const string CatComptes = "Comptes";
    private const string CatJeton = "Jeton d'accès";
    private const string CatSecondFacteur = "Second facteur";
    private const string CatConnexion = "Quotas de connexion";
    private const string CatMotDePasse = "Mots de passe";
    private const string CatReseau = "Réseau";
    private const string CatCourriel = "E-mails";
    private const string CatAudit = "Audit et sessions";

    public ParametresDto Lister()
    {
        var g = guichet.Value;
        var j = jwt.Value;
        var r = reseau.Value;
        var c = courriel.Value;
        var liste = new List<ParametreDto>
        {
            P(CatGuichet, "Guichet:SeuilValidation", "Seuil de validation", Nombre(g.SeuilValidation),
                "Au-delà de ce montant, une opération attend la validation d'un comptable."),
            P(CatGuichet, "Guichet:MontantMinimum", "Montant minimum", Nombre(g.MontantMinimum),
                "Montant le plus bas accepté pour une opération de guichet."),
            P(CatGuichet, "Guichet:MontantMaximum", "Montant maximum", Nombre(g.MontantMaximum),
                "Montant le plus haut accepté pour une opération de guichet."),
            P(CatGuichet, "Guichet:FondsMaximum", "Fonds maximum", Nombre(g.FondsMaximum),
                "Plafond des fonds d'ouverture déclarés pour une caisse."),

            P(CatComptes, "Code:Comptes:DepotInitialMinimum", "Dépôt initial minimum", Nombre(OuvrirCompteRequest.DepotMinimum),
                "À l'ouverture d'un compte par le conseiller."),
            P(CatComptes, "Code:Comptes:DepotInitialMaximum", "Dépôt initial maximum", Nombre(OuvrirCompteRequest.DepotMaximum),
                "Au-delà, l'ouverture est refusée."),
            P(CatComptes, "Code:AccesEnLigne:DelaiCodeApresChangementCourrielHeures", "Délai d'un code après changement d'e-mail",
                Entier((int)ConseilService.DelaiCodeApresChangementCourriel.TotalHours),
                "Heures sans code d'accès en ligne après un changement d'adresse e-mail ; l'ancienne adresse est avertie."),

            P(CatComptes, "Code:AccesEnLigne:DureeCodeHeures", "Durée d'un code d'activation", Entier((int)AccesEnLigne.DureeCode.TotalHours),
                "Heures pendant lesquelles un code envoyé au client reste valable."),

            P(CatJeton, "Jwt:DureeMinutes", "Durée de vie du jeton", Entier(j.DureeMinutes),
                "Minutes de validité d'un jeton d'accès, donc d'une session."),
            P(CatJeton, "Jwt:Emetteur", "Émetteur du jeton", j.Emetteur, "Émetteur inscrit dans les jetons d'accès."),
            P(CatJeton, "Jwt:Audience", "Audience du jeton", j.Audience, "Audience inscrite dans les jetons d'accès."),

            P(CatSecondFacteur, "SecondFacteur:Emetteur", "Nom affiché dans l'application d'authentification",
                secondFacteur.Value.Emetteur, "Nom de l'émetteur du code à 6 chiffres."),
            P(CatSecondFacteur, "Code:SecondFacteur:EchecsMax", "Codes erronés avant blocage", Entier(AuthService.MaxEchecsSecondFacteur),
                "Au-delà, le second facteur reste bloqué jusqu'à sa réinitialisation par un administrateur."),
            P(CatSecondFacteur, "Code:SecondFacteur:DureeDefiMinutes", "Durée du défi de connexion",
                Entier((int)DefiService.Duree.TotalMinutes), "Minutes pour saisir le code après le mot de passe."),
            P(CatSecondFacteur, "Code:SecondFacteur:PasSecondes", "Pas du code (secondes)", Entier(Totp.PasSecondes),
                "Un même code ne peut servir qu'une fois."),
            P(CatSecondFacteur, "Code:SecondFacteur:Chiffres", "Longueur du code", Entier(Totp.Chiffres), "Nombre de chiffres du code."),
            P(CatSecondFacteur, "Code:SecondFacteur:DelaiEnrolementHeures", "Délai d'enrôlement",
                Entier((int)Employe.DelaiEnrolement.TotalHours),
                "Heures laissées après la création ou la réinitialisation pour enrôler l'application ; au-delà, un administrateur doit le réinitialiser."),

            P(CatConnexion, "Code:Connexion:Tentatives", "Tentatives par fenêtre", Entier(AuthentificationExtensions.QuotaTentatives),
                "Connexions, codes, vérifications et changements de mot de passe par adresse IP et par fenêtre."),
            P(CatConnexion, "Code:Connexion:EchecsMotDePasseMax", "Mots de passe erronés avant verrouillage",
                Entier(AuthService.MaxEchecsMotDePasse), "Échecs consécutifs sur un même compte, quelle que soit l'adresse IP."),
            P(CatConnexion, "Code:Connexion:DureeVerrouillageMinutes", "Durée du verrouillage",
                Entier((int)AuthService.DureeVerrouillage.TotalMinutes), "Minutes pendant lesquelles le compte refuse toute connexion."),
            P(CatConnexion, "Code:Connexion:FenetreSecondes", "Fenêtre du quota (secondes)",
                Entier(AuthentificationExtensions.QuotaFenetreSecondes), "Durée de la fenêtre du quota ; au-delà, l'API répond 429."),

            P(CatMotDePasse, "Code:MotDePasse:LongueurMin", "Longueur minimale", Entier(PolitiqueMotDePasse.LongueurMin),
                "Caractères exigés à la création, à la réinitialisation et au changement."),
            P(CatMotDePasse, "Code:MotDePasse:LongueurMax", "Longueur maximale", Entier(PolitiqueMotDePasse.LongueurMax),
                "Caractères acceptés au plus."),
            P(CatMotDePasse, "Code:MotDePasse:ChangementObligatoire", "Changement à la première connexion", Booleen(true),
                "Un mot de passe choisi ou réinitialisé par la RH est provisoire."),

            P(CatMotDePasse, "Code:MotDePasse:DureeLienMinutes", "Durée d'un lien de mot de passe", Entier((int)Employe.DureeLien.TotalMinutes),
                "Minutes pour utiliser le lien reçu par e-mail ; il ne sert qu'une fois."),
            P(CatMotDePasse, "BackOffice:Adresse", "Adresse du back-office dans les e-mails", backOffice.Value.Adresse,
                "Début des liens de mot de passe envoyés aux employés."),

            P(CatReseau, "Reseau:ProxysDeConfiance", "Proxys de confiance", Liste(r.KnownProxies.Select(a => a.ToString())),
                "Adresses dont l'en-tête X-Forwarded-For est cru (le loopback en fait partie)."),
            P(CatReseau, "Reseau:ReseauxDeConfiance", "Réseaux de confiance", Liste(r.KnownIPNetworks.Select(n => n.ToString())),
                "Réseaux (CIDR) dont l'en-tête X-Forwarded-For est cru."),
            P(CatReseau, "Reseau:SautsLus", "Sauts lus dans X-Forwarded-For", Entier(r.ForwardLimit ?? 0),
                "Nombre de proxys traversés avant l'API."),

            P(CatCourriel, "Courriel:Simulation", "Envoi simulé", Booleen(c.Simulation), "Si oui, aucun e-mail ne part réellement."),
            P(CatCourriel, "Courriel:Serveur", "Serveur d'envoi", c.Simulation ? "aucun" : $"{c.Serveur}:{c.Port}", "Serveur SMTP et port."),
            P(CatCourriel, "Courriel:Chiffrement", "Connexion chiffrée", Booleen(c.Chiffrement), "Chiffrement exigé entre l'API et le serveur d'envoi."),
            P(CatCourriel, "Courriel:Expediteur", "Expéditeur", c.Simulation ? "aucun" : c.Expediteur, "Adresse vue par les clients."),
            P(CatCourriel, "Code:Courriel:EssaisMax", "Essais d'envoi", Entier(CourrielAEnvoyer.EssaisMax),
                "Nombre d'essais, répartis sur environ 22 heures, avant d'abandonner un e-mail."),

            P(CatAudit, "Code:Audit:TailleMaxPage", "Taille maximale d'une page du journal", Entier(AuditService.TailleMax),
                "Entrées d'audit renvoyées au plus par appel."),
            P(CatAudit, "Code:Audit:ExportJoursMax", "Période maximale d'un export (jours)", Entier(AdministrationService.ExportJoursMax),
                "Durée la plus longue d'un export du journal d'audit."),
            P(CatAudit, "Code:Sessions:IntervalleActiviteSecondes", "Précision de la dernière activité (secondes)",
                Entier((int)SessionService.IntervalleActivite.TotalSeconds),
                "La dernière activité d'une session n'est mise à jour qu'une fois par intervalle.")
        };
        return new ParametresDto { Elements = liste };
    }

    private static ParametreDto P(string categorie, string cle, string libelle, string valeur, string description) =>
        new()
        {
            Categorie = categorie, Cle = cle, Libelle = libelle, Valeur = valeur, Description = description,
            Source = cle.StartsWith(PrefixeCode, StringComparison.Ordinal) ? SourceParametre.Code : SourceParametre.Configuration
        };

    private static string Nombre(decimal v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Entier(int v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Booleen(bool v) => v ? "true" : "false";
    private static string Liste(IEnumerable<string> valeurs) => string.Join(", ", valeurs);
}
