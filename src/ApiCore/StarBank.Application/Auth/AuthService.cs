using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Employes;
using StarBank.Application.Sessions;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Auth;

public class AuthService(
    IStarBankDbContext db,
    IMotDePasseHasher hasher,
    IJetonService jetons,
    IDefiService defis,
    ISecondFacteurService secondFacteur,
    TimeProvider horloge)
{
    /// <summary>Codes erronés consécutifs au bout desquels le second facteur est bloqué jusqu'à réinitialisation par un administrateur.</summary>
    public const int MaxEchecsSecondFacteur = Employe.EchecsSecondFacteurMax;

    private const string MessageBloque =
        "Second facteur bloqué après 5 codes erronés : demandez à un administrateur de le réinitialiser.";

    /// <summary>Mots de passe erronés consécutifs au bout desquels le compte est verrouillé <see cref="DureeVerrouillage"/>.</summary>
    public const int MaxEchecsMotDePasse = 5;

    public static readonly TimeSpan DureeVerrouillage = TimeSpan.FromMinutes(15);

    private const string MessageVerrouille =
        "Trop de mots de passe erronés : compte verrouillé 15 minutes. Réessayez plus tard ou demandez à la RH de réinitialiser votre mot de passe.";

    private const string MessageEnrolementExpire =
        "Délai d'enrôlement du second facteur dépassé (72 h) : demandez à un administrateur de le réinitialiser.";

    /// <summary>Même réponse pour un lien inconnu, expiré, déjà utilisé ou annulé.</summary>
    public const string CodeLienInvalide = "LienInvalide";

    private const string MessageLienInvalide =
        "Ce lien ne fonctionne plus : il a expiré, il a déjà servi ou un autre l'a remplacé. Demandez-en un nouveau aux ressources humaines.";

    private const string MessageCodeRefuse = "Code incorrect ou déjà utilisé.";

    /// <summary>Une écriture concurrente sur le second facteur (même code, autre essai, réenrôlement) : cette requête-ci est refusée.</summary>
    private async Task EnregistrerSecondFacteurAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new IdentifiantsInvalidesException(MessageCodeRefuse); }
    }

    /// <summary>
    /// Écriture de la première étape (compteur de mots de passe, nouveau secret) pendant qu'une autre requête écrit le même
    /// compteur ou le second facteur : l'écriture concurrente l'emporte et cette connexion est refusée ; l'employé n'a qu'à recommencer.
    /// </summary>
    private async Task EnregistrerConnexionAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new IdentifiantsInvalidesException(); }
    }

    /// <summary>
    /// Vérifie un mot de passe en comptant l'essai AVANT la vérification, comme pour le second facteur : le compteur est un
    /// jeton de concurrence, donc de plusieurs essais simultanés un seul est vérifié. Le dernier essai permis pose le verrou
    /// (<see cref="DureeVerrouillage"/>) dans la même écriture, et le lève s'il est juste : aucun essai ne se glisse entre les deux.
    /// L'appelant a déjà écarté un compte verrouillé, et enregistre lui-même la remise à zéro.
    /// </summary>
    private async Task<bool> VerifierEnComptantAsync(Employe employe, string motDePasse, DateTime maintenant, CancellationToken ct)
    {
        // Le compteur reste au seuil pendant le verrouillage ; une fois celui-ci passé, le compte repart de zéro.
        employe.EchecsMotDePasse = employe.VerrouilleJusqua is null ? employe.EchecsMotDePasse + 1 : 1;
        employe.VerrouilleJusqua = employe.EchecsMotDePasse >= MaxEchecsMotDePasse ? maintenant + DureeVerrouillage : null;
        await EnregistrerConnexionAsync(ct);

        if (!hasher.Verifier(employe.MotDePasseHash, motDePasse)) return false;
        employe.EchecsMotDePasse = 0;
        employe.VerrouilleJusqua = null;
        return true;
    }

    /// <summary>
    /// Première étape : vérifie le mot de passe et renvoie un défi (jamais un jeton d'accès).
    /// Tant que l'enrôlement n'est pas confirmé, un nouveau secret est tiré à chaque connexion.
    /// </summary>
    public async Task<DefiDto> ConnecterAsync(ConnexionRequest req, CancellationToken ct)
    {
        var employe = await db.Employes.FirstOrDefaultAsync(e => e.Login == req.Login, ct);
        var maintenant = horloge.GetUtcNow().UtcDateTime;

        // Même calcul qu'un vrai essai quand le login n'existe pas, que le compte est inactif ou verrouillé : le temps de
        // réponse ne les distingue pas.
        if (employe is null || !employe.Actif || employe.VerrouilleJusqua > maintenant)
            hasher.Verifier(null, req.MotDePasse);
        if (employe is null || !employe.Actif)
            throw new IdentifiantsInvalidesException();

        // Verrouillé : même réponse que le mot de passe soit juste ou faux, pour ne rien apprendre pendant le verrouillage.
        if (employe.VerrouilleJusqua > maintenant)
            throw new AccesRefuseException(MessageVerrouille);

        if (!await VerifierEnComptantAsync(employe, req.MotDePasse, maintenant, ct))
        {
            if (employe.VerrouilleJusqua is not null) throw new AccesRefuseException(MessageVerrouille);
            throw new IdentifiantsInvalidesException();
        }

        var refus = employe.EchecsSecondFacteur >= MaxEchecsSecondFacteur ? MessageBloque
            : employe.EnrolementExpire(maintenant) ? MessageEnrolementExpire
            : null;
        if (refus is not null)
        {
            await EnregistrerConnexionAsync(ct); // le mot de passe était juste : son compteur revient à zéro
            throw new AccesRefuseException(refus);
        }

        EnrolementDto? enrolement = null;
        var etape = EtapesConnexion.Code;
        if (!employe.SecondFacteurActif || employe.SecondFacteurSecret is null)
        {
            var secret = secondFacteur.NouveauSecret(employe.Login);
            employe.SecondFacteurSecret = secret.Chiffre;
            employe.SecondFacteurActif = false;
            enrolement = new EnrolementDto { Secret = secret.Base32, Uri = secret.Uri };
            etape = EtapesConnexion.Enrolement;
        }
        await EnregistrerConnexionAsync(ct); // compteur remis à zéro et, le cas échéant, secret à enrôler

        var defi = defis.Generer(employe, etape);
        return new DefiDto
        {
            Jeton = defi.Jeton,
            Expiration = defi.Expiration,
            Etape = etape,
            Employe = EmployeDto.From(employe),
            Enrolement = enrolement
        };
    }

    /// <summary>
    /// Seconde étape : valide le défi puis le code à 6 chiffres. Succès : jeton d'accès complet.
    /// <paramref name="adresseIp"/> est l'adresse du poste, enregistrée sur la session ouverte et sur l'employé.
    /// <paramref name="identifie"/> reçoit le login et l'identifiant de l'employé dès qu'ils sont connus (journal d'audit).
    /// </summary>
    public async Task<AuthentificationDto> ValiderSecondFacteurAsync(
        SecondFacteurRequest req, string adresseIp, Action<string, Guid>? identifie, CancellationToken ct)
    {
        var defi = await defis.ValiderAsync(req.Defi)
            ?? throw new IdentifiantsInvalidesException("Connexion expirée ou invalide : saisissez de nouveau votre mot de passe.");

        var employe = await db.Employes.FirstOrDefaultAsync(e => e.Id == defi.EmployeId, ct);
        if (employe is null || !employe.Actif || employe.VersionJeton != defi.VersionJeton)
            throw new IdentifiantsInvalidesException("Connexion expirée ou invalide : saisissez de nouveau votre mot de passe.");

        identifie?.Invoke(employe.Login, employe.Id);

        if (employe.EchecsSecondFacteur >= MaxEchecsSecondFacteur)
            throw new AccesRefuseException(MessageBloque);

        if (employe.EnrolementExpire(horloge.GetUtcNow().UtcDateTime))
            throw new AccesRefuseException(MessageEnrolementExpire);

        if (employe.SecondFacteurSecret is null)
            throw new IdentifiantsInvalidesException("Second facteur à reconfigurer : saisissez de nouveau votre mot de passe.");

        // L'essai est compté AVANT de vérifier le code. Le compteur et le dernier pas sont des jetons de concurrence :
        // de deux requêtes simultanées, une seule enregistre, l'autre est refusée sans que son code soit vérifié.
        // Ni une rafale de codes faux ni un même code rejoué en parallèle ne contournent donc le blocage ou l'anti-rejeu.
        employe.EchecsSecondFacteur++;
        await EnregistrerSecondFacteurAsync(ct);

        var pas = secondFacteur.Verifier(employe.SecondFacteurSecret, req.Code, employe.SecondFacteurDernierPas);
        if (pas is null)
        {
            if (employe.EchecsSecondFacteur >= MaxEchecsSecondFacteur)
                throw new AccesRefuseException(MessageBloque);
            throw new IdentifiantsInvalidesException(MessageCodeRefuse);
        }

        employe.SecondFacteurActif = true;
        employe.SecondFacteurDernierPas = pas;
        employe.EchecsSecondFacteur = 0;
        employe.EnrolementAvantLe = null;
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        employe.DerniereConnexion = maintenant;
        employe.DerniereAdresseIp = adresseIp;

        // La session naît avec le jeton : son identifiant (sid) est dans le jeton, son expiration est celle du jeton.
        var sessionId = Guid.NewGuid();
        var jeton = jetons.Generer(employe, sessionId);
        db.Sessions.Add(new SessionEmploye
        {
            Id = sessionId, EmployeId = employe.Id, AdresseIp = adresseIp,
            OuverteLe = maintenant, DerniereActivite = maintenant, ExpireLe = jeton.Expiration
        });
        await EnregistrerSecondFacteurAsync(ct);
        return new AuthentificationDto
        {
            Jeton = jeton.Jeton,
            Expiration = jeton.Expiration,
            Employe = EmployeDto.From(employe)
        };
    }

    /// <summary>
    /// Vérifie le mot de passe de l'employé connecté, sans créer de session (action critique à re-confirmer). Les essais comptent
    /// pour le verrouillage du compte : un poste laissé ouvert ne permet pas de deviner le mot de passe. Verrouillé : toujours faux.
    /// </summary>
    public async Task<ResultatVerificationDto> VerifierMotDePasseAsync(Guid employeId, VerificationRequest req, CancellationToken ct)
    {
        var employe = await db.Employes.FirstOrDefaultAsync(e => e.Id == employeId, ct)
            ?? throw new NotFoundException("Employé", employeId);
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        if (employe.VerrouilleJusqua > maintenant) return new ResultatVerificationDto { Valide = false };

        var valide = await VerifierEnComptantAsync(employe, req.MotDePasse, maintenant, ct);
        if (valide) await EnregistrerConnexionAsync(ct);
        return new ResultatVerificationDto { Valide = valide };
    }

    /// <summary>
    /// Mot de passe choisi avec le lien reçu par e-mail. Le lien ne s'use qu'ici, une fois le nouveau mot de passe accepté :
    /// l'ouvrir ne le consomme pas. Aucune session n'est ouverte, la connexion demande toujours le second facteur.
    /// </summary>
    public async Task ChoisirMotDePasseAsync(ChoisirMotDePasseRequest req, Action<string, Guid>? identifie, CancellationToken ct)
    {
        var empreinte = LienMotDePasse.Empreinte(req.Jeton);
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var employe = await db.Employes.FirstOrDefaultAsync(e => e.LienEmpreinte == empreinte, ct);
        if (employe is null || !employe.LienUtilisable(maintenant)) throw new DomainException(MessageLienInvalide, CodeLienInvalide);
        identifie?.Invoke(employe.Login, employe.Id);

        employe.AnnulerLien();
        employe.MotDePasseHash = hasher.Hasher(req.NouveauMotDePasse);
        employe.DoitChangerMotDePasse = false;
        employe.EchecsMotDePasse = 0;
        employe.VerrouilleJusqua = null;
        employe.VersionJeton++;
        await SessionService.FermerDeEmployeAsync(db, employe.Id, FermetureSession.ChangementMotDePasse, maintenant, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new DomainException(MessageLienInvalide, CodeLienInvalide); }
    }

    public async Task ChangerMotDePasseAsync(Guid employeId, ChangerMotDePasseRequest req, CancellationToken ct)
    {
        var employe = await db.Employes.FirstOrDefaultAsync(e => e.Id == employeId, ct)
            ?? throw new NotFoundException("Employé", employeId);
        if (req.NouveauMotDePasse == req.AncienMotDePasse)
            throw new DomainException("Le nouveau mot de passe doit être différent de l'ancien.");
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        if (employe.VerrouilleJusqua > maintenant)
            throw new IdentifiantsInvalidesException(MessageVerrouille);
        if (!await VerifierEnComptantAsync(employe, req.AncienMotDePasse, maintenant, ct))
            throw new IdentifiantsInvalidesException("Ancien mot de passe incorrect.");

        employe.MotDePasseHash = hasher.Hasher(req.NouveauMotDePasse);
        employe.DoitChangerMotDePasse = false;
        employe.AnnulerLien();
        // Toutes ses sessions sont fermées, y compris celle du jeton qui a servi au changement : il se reconnecte.
        employe.VersionJeton++;
        await SessionService.FermerDeEmployeAsync(db, employe.Id, FermetureSession.ChangementMotDePasse, maintenant, ct);
        await db.SaveChangesAsync(ct);
    }
}
