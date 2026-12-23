using Microsoft.AspNetCore.Authorization;
using StarBank.Domain.Enums;

namespace StarBank.Api.Securite;

/// <summary>Qui peut faire quoi. L'administrateur a tous les droits.</summary>
public static class Politiques
{
    public const string GestionEmployes = nameof(GestionEmployes);
    public const string ConsultationClientele = nameof(ConsultationClientele);
    public const string GestionClientele = nameof(GestionClientele);
    public const string SaisieOperations = nameof(SaisieOperations);
    public const string ValidationOperations = nameof(ValidationOperations);
    public const string Audit = nameof(Audit);
    public const string Administration = nameof(Administration);

    /// <summary>Seules routes accessibles avec un mot de passe provisoire : profil, vérification, changement de mot de passe et déconnexion.</summary>
    public const string MotDePasseProvisoireAccepte = nameof(MotDePasseProvisoireAccepte);

    public static void Configurer(AuthorizationOptions options)
    {
        // Toute route exige un employé authentifié, sauf [AllowAnonymous] explicite.
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new MotDePasseAJourRequirement())
            .Build();
        options.AddPolicy(MotDePasseProvisoireAccepte, p => p.RequireAuthenticatedUser());

        Ajouter(options, GestionEmployes, Role.RH);
        Ajouter(options, ConsultationClientele, Role.Guichetier, Role.Conseiller, Role.Comptable);
        Ajouter(options, GestionClientele, Role.Conseiller);
        // Le guichet donne accès à tous les comptes de la banque : l'ouvrir au conseiller contournerait la limite de son portefeuille.
        Ajouter(options, SaisieOperations, Role.Guichetier);
        Ajouter(options, ValidationOperations, Role.Comptable);
        Ajouter(options, Audit); // administrateur uniquement
        Ajouter(options, Administration); // administrateur uniquement
    }

    private static void Ajouter(AuthorizationOptions options, string nom, params Role[] roles) =>
        options.AddPolicy(nom, p => p
            .RequireRole(roles.Append(Role.Administrateur).Select(r => r.ToString()))
            .AddRequirements(new MotDePasseAJourRequirement()));
}
