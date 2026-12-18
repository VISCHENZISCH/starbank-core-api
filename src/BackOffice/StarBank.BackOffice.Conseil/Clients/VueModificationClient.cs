using StarBank.BackOffice.Commun.Journal;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;

namespace StarBank.BackOffice.Conseil.Clients;

/// <summary>Valeurs du formulaire, telles que saisies. Téléphone et e-mail vides : inchangés.</summary>
public sealed record SaisieCoordonnees(string? Telephone, string? Email, string? Adresse, string? Motif);

/// <summary>Nouvelles coordonnées complètes (les champs laissés vides reprennent les actuelles), ou les erreurs par champ.</summary>
public sealed record ValidationCoordonnees(CoordonneesClient? Coordonnees, string? Motif, IReadOnlyList<string> Changes, IReadOnlyDictionary<string, string> Erreurs);

/// <summary>
/// « Modifier la fiche » : coordonnées du client (pas de maquette : DESIGN.md et Fiche-client.dc.html).
/// Le téléphone et l'e-mail actuels ne sont jamais réaffichés en clair : le formulaire montre leur version masquée
/// et un champ vide les laisse inchangés. L'adresse, déjà visible sur la fiche, est préremplie.
/// </summary>
public sealed class VueModificationClient
{
    public const int MotifMin = VueFicheClient.MotifMin;
    public const int MotifMax = VueFicheClient.MotifMax;
    public const string ErreurGenerale = "";

    public required Guid Id { get; init; }
    public required string Nom { get; init; }
    public required string Initiales { get; init; }
    public required string Numero { get; init; }
    public required string UrlFiche { get; init; }
    /// <summary>Téléphone actuel, masqué.</summary>
    public required string TelephoneActuel { get; init; }

    /// <summary>E-mail actuel, masqué ; « aucun » s'il n'y en a pas.</summary>
    public required string EmailActuel { get; init; }
    public required string AdresseActuelle { get; init; }

    public static VueModificationClient Depuis(FicheClient f) => new()
    {
        Id = f.Client.Id,
        Nom = f.Client.NomComplet,
        Initiales = Revendications.Initiales(f.Client.NomComplet),
        Numero = f.Client.NumeroClient,
        UrlFiche = LiensConseil.FicheClient(f.Client.Id),
        TelephoneActuel = Masquage.Telephone(f.Coordonnees.Telephone),
        EmailActuel = string.IsNullOrWhiteSpace(f.Coordonnees.Email) ? "aucun" : Masquage.Email(f.Coordonnees.Email),
        AdresseActuelle = f.Coordonnees.Adresse,
    };

    public static ValidationCoordonnees Valider(SaisieCoordonnees s, CoordonneesClient actuelles)
    {
        var e = new Dictionary<string, string>();

        var telephone = actuelles.Telephone;
        if (!string.IsNullOrWhiteSpace(s.Telephone))
        {
            if (VueNouveauClient.NormaliserTelephone(s.Telephone) is { } t) telephone = t;
            else e[nameof(SaisieCoordonnees.Telephone)] = "Numéro béninois à 10 chiffres commençant par 01, ex. 01 97 45 45 12.";
        }

        var email = actuelles.Email;
        if (!string.IsNullOrWhiteSpace(s.Email))
        {
            var saisi = s.Email.Trim().ToLowerInvariant();
            if (VueNouveauClient.EmailValide(saisi)) email = saisi;
            else e[nameof(SaisieCoordonnees.Email)] = "Vérifiez l'adresse e-mail, ex. prenom.nom@mail.bj.";
        }

        var adresse = string.IsNullOrWhiteSpace(s.Adresse) ? null : string.Join(' ', s.Adresse.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (adresse is null) e[nameof(SaisieCoordonnees.Adresse)] = "Saisissez l'adresse : ville et quartier.";
        else if (adresse.Length > VueNouveauClient.AdresseMax) e[nameof(SaisieCoordonnees.Adresse)] = $"L'adresse ne doit pas dépasser {VueNouveauClient.AdresseMax} caractères.";

        var motif = VueFicheClient.NettoyerMotif(s.Motif);
        if (motif is null || motif.Length < MotifMin || motif.Length > MotifMax)
            e[nameof(SaisieCoordonnees.Motif)] = $"Le motif doit faire entre {MotifMin} et {MotifMax} caractères.";

        var changes = new List<string>();
        if (e.Count == 0)
        {
            if (telephone != actuelles.Telephone) changes.Add("téléphone");
            if (!string.Equals(email, actuelles.Email, StringComparison.OrdinalIgnoreCase)) changes.Add("e-mail");
            if (adresse != actuelles.Adresse) changes.Add("adresse");
            if (changes.Count == 0)
                e[ErreurGenerale] = "Rien ne change : saisissez un nouveau téléphone, un nouvel e-mail ou une autre adresse.";
        }

        return e.Count > 0
            ? new ValidationCoordonnees(null, null, [], e)
            : new ValidationCoordonnees(new CoordonneesClient(telephone, email, adresse!), motif, changes, e);
    }

    /// <summary>« Coordonnées modifiées (téléphone, adresse) · motif enregistré dans le journal d'audit ».</summary>
    public static string Toast(IReadOnlyList<string> changes) =>
        $"Coordonnées modifiées ({string.Join(", ", changes)}) · motif enregistré dans le journal d'audit";
}
