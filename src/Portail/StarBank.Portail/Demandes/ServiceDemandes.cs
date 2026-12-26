using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StarBank.Portail.Demo;
using StarBank.Portail.Donnees;
using StarBank.Portail.Identite;

namespace StarBank.Portail.Demandes;

public record SaisieDemande(Guid? Cle, string? Pays, string? Civilite, string? Prenom, string? Nom, DateOnly? DateNaissance, string? Courriel,
    string? Telephone, string? Ville, bool AccepteConditions, bool AccepteDonnees, bool CertifieExact);

/// <summary>Ce que le client recevrait par e-mail ; rempli en démonstration seulement.</summary>
public record IdentifiantsDemo(string NumeroClient, string Code);

public record DemandeRecue(string Reference, IdentifiantsDemo? Demonstration = null);

public class ServiceDemandes(PortailDbContext db, EmpreinteCode empreintes, IOptions<PortailOptions> options, TimeProvider horloge)
{
    public const string VersionAccords = "2026-12";
    public const string PaysOuvert = "bj";
    public const int AgeMin = 18;

    /// <summary>Enregistre la demande, ou renvoie les erreurs par champ.</summary>
    public async Task<(DemandeRecue? Recue, Dictionary<string, string> Erreurs)> DeposerAsync(SaisieDemande s, CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var erreurs = Valider(s, DateOnly.FromDateTime(maintenant));
        if (erreurs.Count > 0) return (null, erreurs);

        var cle = s.Cle!.Value;
        if (await db.Demandes.AsNoTracking().FirstOrDefaultAsync(d => d.Cle == cle, ct) is { } deja) return (new(deja.Reference), erreurs);

        var demande = new DemandeOuverture
        {
            Reference = $"DEM-{RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 8)}",
            Cle = cle, Pays = s.Pays!, Civilite = Enum.Parse<Civilite>(s.Civilite!), Prenom = s.Prenom!.Trim(), Nom = s.Nom!.Trim(), DateNaissance = s.DateNaissance!.Value,
            Courriel = s.Courriel!.Trim(), Telephone = Chiffres(s.Telephone), Ville = s.Ville!.Trim(),
            VersionAccords = VersionAccords, RecueLe = maintenant
        };
        db.Demandes.Add(demande);
        var demonstration = options.Value.Demo ? DonneesDemo.AccepterDemande(db, empreintes, demande, maintenant) : null;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Double envoi au même instant : l'index unique a refusé le second, qui reçoit la référence du premier.
            db.ChangeTracker.Clear();
            var premiere = await db.Demandes.AsNoTracking().FirstOrDefaultAsync(d => d.Cle == cle, ct);
            if (premiere is null) throw;
            return (new(premiere.Reference), erreurs);
        }
        return (new(demande.Reference, demonstration), erreurs);
    }

    private static Dictionary<string, string> Valider(SaisieDemande s, DateOnly aujourdhui)
    {
        var e = new Dictionary<string, string>();
        void Texte(string champ, string? valeur, string message, int max)
        {
            if (string.IsNullOrWhiteSpace(valeur)) e[champ] = message;
            else if (valeur.Trim().Length > max || !Affichable(valeur.Trim())) e[champ] = $"{max} caractères au plus, sur une seule ligne.";
        }

        if (s.Cle is null || s.Cle == Guid.Empty) e["cle"] = "Rechargez la page et recommencez.";
        if (s.Pays != PaysOuvert) e["pays"] = "L'ouverture en ligne n'est possible qu'au Bénin pour le moment.";
        if (!Enum.GetNames<Civilite>().Contains(s.Civilite)) e["civilite"] = "Choisissez Monsieur ou Madame.";
        Texte("prenom", s.Prenom, "Saisissez votre prénom.", 100);
        Texte("nom", s.Nom, "Saisissez votre nom.", 100);
        Texte("ville", s.Ville, "Saisissez votre ville.", 100);

        if (s.DateNaissance is not { } naissance) e["dateNaissance"] = "Saisissez votre date de naissance.";
        else if (naissance > aujourdhui || naissance < aujourdhui.AddYears(-120)) e["dateNaissance"] = "Vérifiez votre date de naissance.";
        else if (naissance > aujourdhui.AddYears(-AgeMin)) e["dateNaissance"] = $"Il faut avoir {AgeMin} ans pour ouvrir un compte en ligne.";

        var courriel = s.Courriel?.Trim();
        if (string.IsNullOrEmpty(courriel) || courriel.Length > 254 || !MailAddress.TryCreate(courriel, out var adresse)
            || adresse.Address != courriel || !adresse.Host.Contains('.'))
            e["courriel"] = "Saisissez une adresse e-mail complète, comme nom@exemple.bj.";
        if (Chiffres(s.Telephone).Length is < 8 or > 15) e["telephone"] = "Saisissez un numéro de téléphone complet.";
        if (!s.AccepteConditions || !s.AccepteDonnees || !s.CertifieExact) e["accords"] = "Cochez les trois cases pour envoyer votre demande.";
        return e;
    }

    /// <summary>Ni contrôle, ni caractère invisible, ni caractère interdit en XML (même règle que l'API).</summary>
    private static bool Affichable(string texte)
    {
        foreach (var r in texte.EnumerateRunes())
            if (Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format || (r.Value & 0xFFFE) == 0xFFFE) return false;
        return true;
    }

    private static string Chiffres(string? telephone) => string.Concat((telephone ?? "").Where(char.IsAsciiDigit));
}
