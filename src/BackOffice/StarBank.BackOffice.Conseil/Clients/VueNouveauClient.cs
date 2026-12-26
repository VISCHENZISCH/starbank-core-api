using System.Globalization;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Conseil.ApiCore;

namespace StarBank.BackOffice.Conseil.Clients;

public enum EtapeNouveauClient { Saisie = 1, Verification = 2, Confirmation = 3 }

public sealed record ChoixVue(string Code, string Libelle, bool Choisi, string? Description = null, string? Href = null);

/// <summary>Valeurs du formulaire, telles que saisies (chaînes brutes, réaffichées en cas d'erreur).</summary>
public sealed record SaisieClient(
    string? Prenom, string? Nom, string? DateNaissance, string? Piece, string? NumeroPiece,
    string? RaisonSociale, string? Rccm, string? Telephone, string? Email, string? Adresse, string? Compte, bool PieceVerifiee,
    string? Civilite = null, Guid? Demande = null);

/// <summary>Demande validée, prête pour l'API ; ou la liste des erreurs par champ.</summary>
public sealed record ValidationClient(DemandeClient? Demande, IReadOnlyDictionary<string, string> Erreurs);

/// <summary>Écran « Nouveau client », déjà mis en forme.</summary>
public sealed class VueNouveauClient
{
    public const int NomMax = 100;
    public const int AdresseMax = 120;
    public const int EmailMax = AdresseCourriel.Max;
    public const int PieceMin = 5;
    public const int PieceMax = 30;
    public const int RccmMax = 40;
    public const int AgeMinimum = 18;
    public const string Devise = "XOF";

    public required TypeClient Type { get; init; }
    public required IReadOnlyList<ChoixVue> Types { get; init; }
    public required IReadOnlyList<ChoixVue> Pieces { get; init; }
    public required IReadOnlyList<ChoixVue> Comptes { get; init; }
    public required string DateMax { get; init; }

    public bool Professionnel => Type == TypeClient.Professionnel;

    public static IReadOnlyList<EtapeVue> Etapes(EtapeNouveauClient courante) =>
        EtapeVue.Lister((int)courante, "Identité et compte", "Vérification", "Confirmation");

    public static string Adresse(TypeClient type) =>
        type == TypeClient.Professionnel ? LiensConseil.NouveauClient + "?type=pro" : LiensConseil.NouveauClient;

    // ---------- Codes ----------

    public static TypeClient LireType(string? code) => code == "pro" ? TypeClient.Professionnel : TypeClient.Particulier;
    public static string CodeType(TypeClient t) => t == TypeClient.Professionnel ? "pro" : "particulier";

    private static readonly (PieceIdentite Piece, string Code, string Libelle)[] DefinitionsPieces =
    [
        (PieceIdentite.CarteIdentite, "cni", "Carte d'identité"),
        (PieceIdentite.Cip, "cip", "CIP"),
        (PieceIdentite.Passeport, "passeport", "Passeport"),
        (PieceIdentite.CarteSejour, "sejour", "Carte de séjour"),
    ];

    public static PieceIdentite? LirePiece(string? code) =>
        DefinitionsPieces.Where(d => d.Code == code).Select(d => (PieceIdentite?)d.Piece).FirstOrDefault();

    public static string CodePiece(PieceIdentite p) => DefinitionsPieces.First(d => d.Piece == p).Code;
    public static string LibellePiece(PieceIdentite p) => DefinitionsPieces.First(d => d.Piece == p).Libelle;

    private static readonly (TypeCompte Type, string Code, string Libelle, string Description)[] DefinitionsComptes =
    [
        (TypeCompte.Courant, "courant", "Courant", "Opérations du quotidien, carte et virements."),
        (TypeCompte.Epargne, "epargne", "Épargne", "Épargne rémunérée, retraits limités."),
        (TypeCompte.Professionnel, "pro", "Professionnel", "Pour l'activité déclarée au RCCM."),
    ];

    /// <summary>Un particulier ouvre un compte courant ou épargne ; un professionnel, un compte professionnel.</summary>
    public static IReadOnlyList<TypeCompte> ComptesPermis(TypeClient t) =>
        t == TypeClient.Professionnel ? [TypeCompte.Professionnel] : [TypeCompte.Courant, TypeCompte.Epargne];

    public static TypeCompte? LireCompte(string? code) =>
        DefinitionsComptes.Where(d => d.Code == code).Select(d => (TypeCompte?)d.Type).FirstOrDefault();

    public static string CodeCompte(TypeCompte t) => DefinitionsComptes.First(d => d.Type == t).Code;
    public static string LibelleCompte(TypeCompte t) => "Compte " + DefinitionsComptes.First(d => d.Type == t).Libelle.ToLowerInvariant();

    public static Civilite? LireCivilite(string? code) => Enum.GetValues<Civilite>().Where(c => c.ToString() == code).Select(c => (Civilite?)c).FirstOrDefault();

    // ---------- Lecture des champs ----------

    /// <summary>« +229 01 97 45 45 12 », « 0197454512 », « 00229 01.97.45.45.12 » → « +229 01 97 45 45 12 » ; null sinon.</summary>
    public static string? NormaliserTelephone(string? saisie)
    {
        if (string.IsNullOrWhiteSpace(saisie)) return null;
        var t = saisie.Trim();
        if (t.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '.' or '-' or '+' or '\u00A0'))) return null;
        var chiffres = new string(t.Where(char.IsAsciiDigit).ToArray());
        if (t.StartsWith('+') && chiffres.StartsWith("229")) chiffres = chiffres[3..];
        else if (chiffres.StartsWith("00229")) chiffres = chiffres[5..];
        else if (t.StartsWith('+')) return null;
        if (chiffres.Length != 10 || !chiffres.StartsWith("01")) return null;
        return $"+229 {chiffres[..2]} {chiffres[2..4]} {chiffres[4..6]} {chiffres[6..8]} {chiffres[8..]}";
    }

    /// <summary>Lettres (accents compris), espaces, traits d'union et apostrophes ; au moins une lettre.</summary>
    public static bool NomValide(string nom) =>
        nom.Any(char.IsLetter) && nom.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '’' or '.');

    private static string? Nettoyer(string? t) =>
        string.IsNullOrWhiteSpace(t) ? null : string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // ---------- Validation ----------

    public static ValidationClient Valider(TypeClient type, SaisieClient s, Guid cle, DateOnly aujourdhui)
    {
        var e = new Dictionary<string, string>();
        string prenom = "", nom;
        DateOnly? naissance = null;
        PieceIdentite? piece = null;
        string? numeroPiece = null, rccm = null;

        if (type == TypeClient.Particulier)
        {
            prenom = Nettoyer(s.Prenom) ?? "";
            if (prenom.Length == 0) e[nameof(SaisieClient.Prenom)] = "Saisissez le prénom.";
            else if (prenom.Length > NomMax || !NomValide(prenom)) e[nameof(SaisieClient.Prenom)] = $"Le prénom ne contient que des lettres, {NomMax} au plus.";

            nom = Nettoyer(s.Nom) ?? "";
            if (nom.Length == 0) e[nameof(SaisieClient.Nom)] = "Saisissez le nom.";
            else if (nom.Length > NomMax || !NomValide(nom)) e[nameof(SaisieClient.Nom)] = $"Le nom ne contient que des lettres, {NomMax} au plus.";

            if (!DateOnly.TryParseExact(s.DateNaissance?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                e[nameof(SaisieClient.DateNaissance)] = "Saisissez la date de naissance.";
            else if (d > aujourdhui.AddYears(-AgeMinimum))
                e[nameof(SaisieClient.DateNaissance)] = $"Le client doit avoir au moins {AgeMinimum} ans : un mineur passe par la direction d'agence.";
            else if (d < aujourdhui.AddYears(-120))
                e[nameof(SaisieClient.DateNaissance)] = "Vérifiez l'année de naissance.";
            else naissance = d;

            piece = LirePiece(s.Piece);
            if (piece is null) e[nameof(SaisieClient.Piece)] = "Choisissez le type de pièce.";
            numeroPiece = Nettoyer(s.NumeroPiece)?.ToUpperInvariant();
            // Comme l'API Core : la longueur se compte après normalisation (sans espaces ni tirets).
            var normalise = new string((numeroPiece ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
            if (numeroPiece is null || normalise.Length < PieceMin || normalise.Length > PieceMax
                || !numeroPiece.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '/'))
                e[nameof(SaisieClient.NumeroPiece)] = $"Le numéro de la pièce fait de {PieceMin} à {PieceMax} lettres ou chiffres.";
        }
        else
        {
            nom = Nettoyer(s.RaisonSociale) ?? "";
            if (nom.Length == 0) e[nameof(SaisieClient.RaisonSociale)] = "Saisissez la raison sociale.";
            else if (nom.Length > NomMax) e[nameof(SaisieClient.RaisonSociale)] = $"La raison sociale ne doit pas dépasser {NomMax} caractères.";

            rccm = Nettoyer(s.Rccm)?.ToUpperInvariant();
            if (rccm is null || rccm.Length < PieceMin || rccm.Length > RccmMax
                || !rccm.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '/' or '.'))
                e[nameof(SaisieClient.Rccm)] = "Saisissez le numéro RCCM, ex. RB/COT/23 B 12345.";
        }

        var telephone = NormaliserTelephone(s.Telephone);
        if (telephone is null) e[nameof(SaisieClient.Telephone)] = "Numéro béninois à 10 chiffres commençant par 01, ex. 01 97 45 45 12.";

        var email = Nettoyer(s.Email)?.ToLowerInvariant();
        if (email is not null && !AdresseCourriel.Valide(email)) e[nameof(SaisieClient.Email)] = AdresseCourriel.Erreur;
        else if (email is null && s.Demande is not null) e[nameof(SaisieClient.Email)] = "Saisissez l'e-mail : le client y reçoit son numéro et son code d'activation.";

        var adresse = Nettoyer(s.Adresse);
        if (adresse is null) e[nameof(SaisieClient.Adresse)] = "Saisissez l'adresse : ville et quartier.";
        else if (adresse.Length > AdresseMax) e[nameof(SaisieClient.Adresse)] = $"L'adresse ne doit pas dépasser {AdresseMax} caractères.";

        var compte = LireCompte(s.Compte);
        if (compte is null || !ComptesPermis(type).Contains(compte.Value)) e[nameof(SaisieClient.Compte)] = "Choisissez le compte principal.";

        if (!s.PieceVerifiee)
            e[nameof(SaisieClient.PieceVerifiee)] = type == TypeClient.Professionnel
                ? "Cochez la case : l'extrait RCCM original doit être vérifié."
                : "Cochez la case : la pièce originale doit être vérifiée.";

        if (e.Count > 0) return new ValidationClient(null, e);
        return new ValidationClient(new DemandeClient(cle, type, prenom, nom, naissance, piece, numeroPiece, rccm,
            telephone!, email, adresse!, compte!.Value, Devise,
            type == TypeClient.Particulier ? LireCivilite(s.Civilite) : null, s.Demande), e);
    }

    // ---------- Mise en forme ----------

    public static VueNouveauClient Depuis(TypeClient type, SaisieClient s, DateOnly aujourdhui)
    {
        var permis = ComptesPermis(type);
        var compte = LireCompte(s.Compte) is { } c && permis.Contains(c) ? c : permis[0];
        var piece = LirePiece(s.Piece) ?? PieceIdentite.CarteIdentite;
        return new VueNouveauClient
        {
            Type = type,
            Types =
            [
                new("particulier", "Particulier", type == TypeClient.Particulier, Href: Adresse(TypeClient.Particulier)),
                new("pro", "Professionnel", type == TypeClient.Professionnel, Href: Adresse(TypeClient.Professionnel)),
            ],
            Pieces = DefinitionsPieces.Select(d => new ChoixVue(d.Code, d.Libelle, d.Piece == piece)).ToList(),
            Comptes = DefinitionsComptes.Where(d => permis.Contains(d.Type))
                .Select(d => new ChoixVue(d.Code, d.Libelle, d.Type == compte, d.Description)).ToList(),
            DateMax = aujourdhui.AddYears(-AgeMinimum).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>« Akpédjé Houénou » ou la raison sociale.</summary>
    public static string NomComplet(DemandeClient d) => string.IsNullOrEmpty(d.Prenom) ? d.Nom : $"{d.Prenom} {d.Nom}";

    /// <summary>Ligne d'identité de la fenêtre de vérification.</summary>
    public static string Identite(DemandeClient d) => d.Type == TypeClient.Professionnel
        ? $"Professionnel · RCCM {d.Rccm}"
        : $"Particulier · {(d.Civilite is { } c ? c + " · " : "")}né(e) le {d.DateNaissance!.Value.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture)} · {LibellePiece(d.Piece!.Value)} {d.NumeroPiece}";
}
