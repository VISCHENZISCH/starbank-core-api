using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using StarBank.Portail.Donnees;

namespace StarBank.Portail.Identite;

public enum Issue { Accepte, Refuse, AccesGele, MotDePasseFaible }

public record Resultat(Issue Issue, Utilisateur? Utilisateur = null, EtapeSession Etape = EtapeSession.SecondFacteur, string? Detail = null);

public record Enrolement(string Cle, string Adresse, string ImageQr);

/// <summary>
/// Activation, mot de passe et double authentification. Chaque essai est compté AVANT d'être vérifié :
/// des essais simultanés ne donnent pas plus de chances. Un refus ne dit jamais si le client existe.
/// </summary>
public class ServiceIdentite(PortailDbContext db, UserManager<Utilisateur> utilisateurs, EmpreinteCode empreintes,
    ServiceSessions sessions, TimeProvider horloge)
{
    public const int EssaisCodeMax = 5;

    /// <summary>Un code reste accepté environ 90 secondes : on refuse sa réutilisation un peu plus longtemps.</summary>
    private static readonly TimeSpan MemoireCode = TimeSpan.FromMinutes(4);

    private static readonly string HashFactice = new PasswordHasher<Utilisateur>().HashPassword(null!, Guid.NewGuid().ToString("N"));

    private DateTime Maintenant => horloge.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Première activation, ou réactivation après un oubli : un nouveau code envoyé par la banque remplace le mot de passe
    /// et la double authentification, et ferme les sessions ouvertes.
    /// </summary>
    public async Task<Resultat> ActiverAsync(string numeroClient, string code, string motDePasse, CancellationToken ct)
    {
        numeroClient = numeroClient.Trim().ToUpperInvariant();
        code = code.Replace(" ", "");
        if (!NumeroPlausible(numeroClient)) return new(Issue.Refuse);
        // Avant de toucher au code : un mot de passe trop faible ne doit pas consommer un essai.
        var candidat = new Utilisateur { UserName = numeroClient };
        foreach (var regle in utilisateurs.PasswordValidators)
            if (await regle.ValidateAsync(utilisateurs, candidat, motDePasse) is { Succeeded: false } r)
                return new(Issue.MotDePasseFaible, Detail: string.Join(" ", r.Errors.Select(e => e.Description)));

        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.NumeroClient == numeroClient, ct);
        if (client is not { Acces: EtatAcces.Actif, CodeEmpreinte: { } empreinte } || client.CodeExpireLe is not { } fin || fin <= Maintenant)
            return new(Issue.Refuse);
        if (await CompterEssaiAsync(client.Id, empreinte, ct) is not { } essais || !empreintes.Correspond(client.Id, code, empreinte))
            return new(Issue.Refuse);

        essais.Utilise = true;
        essais.Version = Guid.NewGuid();
        var utilisateur = await db.Users.FirstOrDefaultAsync(u => u.ClientId == client.Id, ct);
        var nouveau = utilisateur is null;
        utilisateur ??= new Utilisateur { ClientId = client.Id, UserName = numeroClient };
        utilisateur.PasswordHash = utilisateurs.PasswordHasher.HashPassword(utilisateur, motDePasse);
        utilisateur.TwoFactorEnabled = false;
        utilisateur.LockoutEnd = null;
        utilisateur.AccessFailedCount = 0;
        utilisateur.DernierCode = null;
        if (!nouveau) await sessions.RetirerToutesAsync(utilisateur.Id, ct);

        try
        {
            // Même contexte de base : le code consommé, le mot de passe et les sessions partent dans le même enregistrement.
            var r = nouveau ? await utilisateurs.CreateAsync(utilisateur) : await utilisateurs.UpdateSecurityStampAsync(utilisateur);
            if (!r.Succeeded) return new(Issue.Refuse);
            if (!(await utilisateurs.ResetAuthenticatorKeyAsync(utilisateur)).Succeeded) return new(Issue.Refuse);
        }
        catch (DbUpdateException) { return new(Issue.Refuse); } // code utilisé au même instant
        return new(Issue.Accepte, utilisateur, EtapeSession.Enrolement);
    }

    public async Task<Resultat> VerifierMotDePasseAsync(string numeroClient, string motDePasse, CancellationToken ct)
    {
        var utilisateur = NumeroPlausible(numeroClient.Trim()) ? await utilisateurs.FindByNameAsync(numeroClient.Trim()) : null;
        var essaisAvant = utilisateur?.AccessFailedCount ?? 0;
        if (utilisateur is null || !await CompterEssaiAsync(utilisateur))
        {
            // Même durée que pour un client connu.
            utilisateurs.PasswordHasher.VerifyHashedPassword(null!, HashFactice, motDePasse);
            return new(Issue.Refuse);
        }
        if (!await utilisateurs.CheckPasswordAsync(utilisateur, motDePasse)) return new(Issue.Refuse);
        if (!await db.Clients.AnyAsync(c => c.Id == utilisateur.ClientId && c.Acces == EtatAcces.Actif, ct)) return new(Issue.AccesGele);

        // Cet essai était bon : il ne compte pas. Les précédents ne s'effacent qu'après le second facteur.
        utilisateur.AccessFailedCount = essaisAvant;
        utilisateur.LockoutEnd = null;
        if (!(await utilisateurs.UpdateAsync(utilisateur)).Succeeded) return new(Issue.Refuse);
        return new(Issue.Accepte, utilisateur, utilisateur.TwoFactorEnabled ? EtapeSession.SecondFacteur : EtapeSession.Enrolement);
    }

    /// <summary>De quoi installer l'application d'authentification ; null si elle l'est déjà.</summary>
    public async Task<Enrolement?> PreparerEnrolementAsync(Guid utilisateurId)
    {
        if (await utilisateurs.FindByIdAsync(utilisateurId.ToString()) is not { TwoFactorEnabled: false } utilisateur) return null;
        var cle = await utilisateurs.GetAuthenticatorKeyAsync(utilisateur);
        if (cle is null)
        {
            await utilisateurs.ResetAuthenticatorKeyAsync(utilisateur);
            cle = (await utilisateurs.GetAuthenticatorKeyAsync(utilisateur))!;
        }
        var adresse = $"otpauth://totp/StarBank:{Uri.EscapeDataString(utilisateur.UserName!)}?secret={cle}&issuer=StarBank&digits=6";
        using var donnees = QRCodeGenerator.GenerateQrCode(adresse, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(donnees).GetGraphic(4);
        return new(cle, adresse, "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg)));
    }

    /// <summary>Vérifie le code de l'application. Pendant l'enrôlement, le premier code juste installe la double authentification.</summary>
    public async Task<Resultat> VerifierCodeAsync(SessionClient session, string code)
    {
        code = code.Replace(" ", "");
        // Identity lit le code comme un nombre : « +12345 » ou « 0123456 » contourneraient l'anti-rejeu, qui compare du texte.
        if (code.Length != 6 || !code.All(char.IsAsciiDigit)) code = "";
        var utilisateur = await utilisateurs.FindByIdAsync(session.UtilisateurId.ToString());
        if (utilisateur is null || session.Etape == EtapeSession.Ouverte || !await CompterEssaiAsync(utilisateur)) return new(Issue.Refuse);
        if (utilisateur.DernierCode == code && Maintenant - utilisateur.DernierCodeLe < MemoireCode) return new(Issue.Refuse);
        if (!await utilisateurs.VerifyTwoFactorTokenAsync(utilisateur, TokenOptions.DefaultAuthenticatorProvider, code)) return new(Issue.Refuse);

        utilisateur.TwoFactorEnabled = true;
        utilisateur.DernierCode = code;
        utilisateur.DernierCodeLe = Maintenant;
        utilisateur.DerniereConnexion = Maintenant;
        utilisateur.AccessFailedCount = 0;
        utilisateur.LockoutEnd = null;
        return (await utilisateurs.UpdateAsync(utilisateur)).Succeeded
            ? new(Issue.Accepte, utilisateur, EtapeSession.Ouverte)
            : new(Issue.Refuse); // même code envoyé deux fois au même instant
    }

    /// <summary>PostgreSQL refuse par exemple l'octet nul : rien d'autre qu'un numéro n'arrive jusqu'à la base.</summary>
    private static bool NumeroPlausible(string numero) =>
        numero.Length <= 20 && numero.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    /// <summary>Compte un essai de mot de passe ou de code ; false si le client est bloqué ou si un autre essai passait au même instant.</summary>
    private async Task<bool> CompterEssaiAsync(Utilisateur utilisateur) =>
        !await utilisateurs.IsLockedOutAsync(utilisateur) && (await utilisateurs.AccessFailedAsync(utilisateur)).Succeeded;

    private async Task<EssaisActivation?> CompterEssaiAsync(Guid clientId, string empreinte, CancellationToken ct)
    {
        var essais = await db.EssaisActivation.FirstOrDefaultAsync(e => e.ClientId == clientId, ct);
        if (essais is null) db.EssaisActivation.Add(essais = new EssaisActivation { ClientId = clientId });
        if (essais.CodeEmpreinte != empreinte) (essais.CodeEmpreinte, essais.Essais, essais.Utilise) = (empreinte, 0, false);
        if (essais.Utilise || essais.Essais >= EssaisCodeMax) return null;
        essais.Essais++;
        essais.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return null; }
        return essais;
    }
}
