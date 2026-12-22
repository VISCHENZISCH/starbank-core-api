using System.Globalization;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.Conseil.ApiCore;

namespace StarBank.BackOffice.Conseil.Clients;

public enum EtapeOuverture { Client = 1, Details = 2, Verification = 3, Confirmation = 4 }

public sealed record EtapeVue(int Numero, string Libelle, bool Faite, bool Courante);

/// <param name="IntituleParDefaut">Repris par le script quand l'employé change de type sans avoir touché à l'intitulé.</param>
public sealed record TypeCompteVue(string Code, string Libelle, string Description, string? Tag, string IntituleParDefaut, bool Choisi);

/// <param name="Court">Libellé du récapitulatif (« Espèces », « Virement CPT-0091 »).</param>
public sealed record OrigineVue(string Code, string Libelle, string Court, bool Choisie);

public sealed record ClientChoixVue(string Initiales, string Nom, string Ligne, string Href);

/// <summary>Valeurs du formulaire, telles que saisies (chaînes brutes, réaffichées en cas d'erreur).</summary>
public sealed record SaisieOuverture(string? Type, string? Intitule, string? Origine, string? Depot, string? Justificatif, string? Motif);

/// <summary>Demande validée, prête pour l'API ; ou la liste des erreurs par champ.</summary>
public sealed record ValidationOuverture(DemandeOuverture? Demande, IReadOnlyDictionary<string, string> Erreurs);

/// <summary>Écran « Ouvrir un compte » (Ouvrir-compte.dc.html), déjà mis en forme : la vue ne calcule rien.</summary>
public sealed class VueOuvertureCompte
{
    public const decimal DepotMinimum = 10_000m;
    public const decimal DepotMaximum = 100_000_000m;
    public const int IntituleMax = 60;
    public const int JustificatifMax = 40;
    public const int MotifMin = 20;
    public const int MotifMax = 500;
    public const string Devise = "XOF";
    public static readonly decimal[] MontantsRapides = [10_000m, 50_000m, 100_000m];

    public required Guid ClientId { get; init; }
    public required string Nom { get; init; }
    public required string NomCourt { get; init; }
    public required string Initiales { get; init; }
    public required string Numero { get; init; }
    public required string Ligne { get; init; }
    public required string UrlFiche { get; init; }

    public required IReadOnlyList<TypeCompteVue> Types { get; init; }
    public required IReadOnlyList<OrigineVue> Origines { get; init; }

    public required string Intitule { get; init; }
    public required string Depot { get; init; }
    public required string? Justificatif { get; init; }
    public required string? Motif { get; init; }

    /// <summary>Récapitulatif : « 50 000 F » ou « — » tant que le montant n'est pas lisible.</summary>
    public required string RecapMontant { get; init; }
    public required string RecapType { get; init; }
    public required string RecapOrigine { get; init; }

    public TypeCompteVue TypeChoisi => Types.First(t => t.Choisi);
    public OrigineVue OrigineChoisie => Origines.First(o => o.Choisie);

    public static IReadOnlyList<EtapeVue> Etapes(EtapeOuverture courante) =>
        new[] { "Client", "Type et détails", "Vérification", "Confirmation" }
            .Select((l, i) => new EtapeVue(i + 1, l, i + 1 < (int)courante, i + 1 == (int)courante)).ToList();

    public static string Adresse(Guid? client) => client is { } id ? $"{LiensConseil.OuvrirCompte}?client={id}" : LiensConseil.OuvrirCompte;

    // ---------- Types et origines ----------

    private static readonly (TypeCompte Type, string Code, string Libelle, string Description, string Intitule)[] DefinitionsTypes =
    [
        (TypeCompte.Courant, "courant", "Courant", "Opérations du quotidien, carte et virements.", "Compte courant"),
        (TypeCompte.Epargne, "epargne", "Épargne", "Épargne rémunérée, retraits limités.", "Épargne"),
        (TypeCompte.Professionnel, "pro", "Professionnel", "Pour une activité déclarée, justificatif requis.", "Compte professionnel"),
    ];

    public static TypeCompte? LireType(string? code) =>
        DefinitionsTypes.Where(d => d.Code == code).Select(d => (TypeCompte?)d.Type).FirstOrDefault();

    public static string CodeType(TypeCompte t) => DefinitionsTypes.First(d => d.Type == t).Code;

    public static string LibelleType(TypeCompte t) => DefinitionsTypes.First(d => d.Type == t).Libelle;

    public static string IntituleParDefaut(TypeCompte t) => DefinitionsTypes.First(d => d.Type == t).Intitule;

    public static OrigineDepot? LireOrigine(string? code) => code switch
    {
        "especes" => OrigineDepot.Especes,
        "virement" => OrigineDepot.Virement,
        _ => null
    };

    /// <summary>Compte courant actif du client, d'où un virement peut alimenter le dépôt initial.</summary>
    public static CompteClient? CompteSource(FicheClient f) =>
        f.Comptes.FirstOrDefault(c => c.Type != TypeCompte.Epargne && c.Statut == StatutCompte.Actif);

    // ---------- Montant ----------

    /// <summary>« 50 000 », « 50000 F », « 50 000 » → 50 000 ; null si illisible (décimales, lettres, vide).</summary>
    public static decimal? LireMontant(string? saisie)
    {
        if (string.IsNullOrWhiteSpace(saisie)) return null;
        var t = new string(saisie.Where(c => !char.IsWhiteSpace(c) && c != '\u00A0' && c != '\u202F').ToArray());
        if (t.EndsWith('F') || t.EndsWith('f')) t = t[..^1];
        if (t.Length is 0 or > 12 || !t.All(char.IsAsciiDigit)) return null;
        return decimal.Parse(t, CultureInfo.InvariantCulture);
    }

    // ---------- Validation ----------

    public static ValidationOuverture Valider(SaisieOuverture s, FicheClient fiche, Guid cle)
    {
        var erreurs = new Dictionary<string, string>();
        var type = LireType(s.Type);
        if (type is null) erreurs[nameof(SaisieOuverture.Type)] = "Choisissez un type de compte.";
        else if (type == TypeCompte.Professionnel && fiche.Client.Type != TypeClient.Professionnel)
            erreurs[nameof(SaisieOuverture.Type)] = "Un compte professionnel est réservé à un client professionnel.";

        var intitule = string.IsNullOrWhiteSpace(s.Intitule) ? (type is { } t0 ? IntituleParDefaut(t0) : "") : s.Intitule.Trim();
        if (intitule.Length > IntituleMax) erreurs[nameof(SaisieOuverture.Intitule)] = $"L'intitulé ne doit pas dépasser {IntituleMax} caractères.";

        var origine = LireOrigine(s.Origine);
        var source = CompteSource(fiche);
        if (origine is null || (origine == OrigineDepot.Virement && source is null))
            erreurs[nameof(SaisieOuverture.Origine)] = "Choisissez l'origine du dépôt.";

        var montant = LireMontant(s.Depot);
        if (montant is null)
            erreurs[nameof(SaisieOuverture.Depot)] = "Saisissez un montant en francs, sans décimales.";
        else if (montant < DepotMinimum)
            erreurs[nameof(SaisieOuverture.Depot)] = $"Le dépôt initial doit être d'au moins {Format.Francs(DepotMinimum)}.";
        else if (montant > DepotMaximum)
            erreurs[nameof(SaisieOuverture.Depot)] = $"Au-delà de {Format.Francs(DepotMaximum)}, l'ouverture passe par la direction d'agence.";
        else if (origine == OrigineDepot.Virement && source is not null && source.Solde < montant)
            erreurs[nameof(SaisieOuverture.Depot)] = $"Solde insuffisant sur {source.Numero} : {Format.Francs(source.Solde)}.";

        var justificatif = string.IsNullOrWhiteSpace(s.Justificatif) ? null : s.Justificatif.Trim();
        if (justificatif is { Length: > JustificatifMax })
            erreurs[nameof(SaisieOuverture.Justificatif)] = $"La référence ne doit pas dépasser {JustificatifMax} caractères.";
        else if (type == TypeCompte.Professionnel && justificatif is null)
            erreurs[nameof(SaisieOuverture.Justificatif)] = "Un compte professionnel exige la référence du justificatif (RCCM).";

        var motif = string.IsNullOrWhiteSpace(s.Motif) ? null : s.Motif.Trim();
        if (motif is null || motif.Length < MotifMin || motif.Length > MotifMax)
            erreurs[nameof(SaisieOuverture.Motif)] = $"Le motif doit faire entre {MotifMin} et {MotifMax} caractères.";

        if (erreurs.Count > 0) return new ValidationOuverture(null, erreurs);
        return new ValidationOuverture(new DemandeOuverture(cle, fiche.Client.Id, type!.Value, intitule, Devise, montant!.Value,
            origine!.Value, origine == OrigineDepot.Virement ? source!.Numero : null, justificatif, motif!), erreurs);
    }

    // ---------- Mise en forme ----------

    public static VueOuvertureCompte Depuis(FicheClient f, SaisieOuverture s)
    {
        var c = f.Client;
        var typeChoisi = LireType(s.Type) ?? TypeCompte.Epargne;
        var courant = f.Comptes.FirstOrDefault(x => x.Type != TypeCompte.Epargne);
        var aEpargne = f.Comptes.Any(x => x.Type == TypeCompte.Epargne);
        var source = CompteSource(f);
        var origineChoisie = LireOrigine(s.Origine) is OrigineDepot.Virement && source is not null ? "virement" : "especes";

        var origines = new List<OrigineVue> { new("especes", "Espèces au guichet", "Espèces", origineChoisie == "especes") };
        if (source is not null)
            origines.Add(new("virement", $"Virement depuis {source.Numero}", $"Virement {source.Numero}", origineChoisie == "virement"));

        var montant = LireMontant(s.Depot);
        return new VueOuvertureCompte
        {
            ClientId = c.Id,
            Nom = c.NomComplet,
            NomCourt = c.Type == TypeClient.Professionnel ? c.NomComplet : Revendications.NomCourt(c.NomComplet),
            Initiales = Revendications.Initiales(c.NomComplet),
            Numero = c.NumeroClient,
            Ligne = $"{c.NumeroClient} · {(c.Type == TypeClient.Professionnel ? "Professionnel" : "Particulier")} · {(f.IdentiteVerifieeLe is null ? "identité à vérifier" : "identité vérifiée")}",
            UrlFiche = LiensConseil.FicheClient(c.Id),
            Types = DefinitionsTypes.Select(d => new TypeCompteVue(d.Code, d.Libelle, d.Description,
                d.Type switch
                {
                    TypeCompte.Courant when courant is { Type: TypeCompte.Courant } => $"Déjà détenu · {courant.Numero}",
                    TypeCompte.Epargne when !aEpargne => "Recommandé",
                    TypeCompte.Professionnel => "RCCM demandé",
                    _ => null
                },
                d.Intitule, d.Type == typeChoisi)).ToList(),
            Origines = origines,
            Intitule = s.Intitule ?? IntituleParDefaut(typeChoisi),
            Depot = s.Depot ?? "",
            Justificatif = s.Justificatif,
            Motif = s.Motif,
            RecapMontant = montant is { } m ? Format.Francs(m) : "—",
            RecapType = "Compte " + LibelleType(typeChoisi).ToLowerInvariant(),
            RecapOrigine = origines.First(o => o.Choisie).Court,
        };
    }

    public static ClientChoixVue Choix(ClientResume c) => new(
        Revendications.Initiales(c.NomComplet), c.NomComplet,
        $"{c.NumeroClient} · {(c.Type == TypeClient.Professionnel ? "Professionnel" : "Particulier")} · {c.NombreComptes} {(c.NombreComptes == 1 ? "compte" : "comptes")}",
        Adresse(c.Id));
}
