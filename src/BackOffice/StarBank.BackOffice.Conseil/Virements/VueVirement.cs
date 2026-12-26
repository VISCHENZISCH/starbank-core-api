using System.Globalization;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Virements;

/// <summary>Valeurs du formulaire, telles que saisies.</summary>
public sealed record SaisieVirement(string? Destination, string? Beneficiaire, string? Montant, string? Libelle);

/// <summary>Demande validée, prête pour l'API ; ou la liste des erreurs par champ.</summary>
public sealed record ValidationVirement(DemandeVirement? Demande, IReadOnlyDictionary<string, string> Erreurs);

public sealed record CompteChoixVue(string Titulaire, string Ligne, string Href);

/// <summary>Écran « Faire un virement », déjà mis en forme.</summary>
public sealed class VueVirement
{
    public const int NumeroMax = 20;
    public const int BeneficiaireMax = 201;
    public const int LibelleMin = 3;
    public const int LibelleMax = 100;

    public required string Numero { get; init; }
    public required string Titulaire { get; init; }
    public required string Ligne { get; init; }
    public required string Solde { get; init; }

    /// <summary>Compte bloqué, clôturé ou vide : pourquoi aucun virement n'est possible.</summary>
    public string? Empechement { get; init; }

    public string UrlCompte => LiensConseil.Compte(Numero);

    public static string Adresse(string? numero = null) =>
        LiensConseil.Virement + (numero is null ? "" : "?compte=" + Uri.EscapeDataString(numero));

    public static VueVirement Depuis(DetailCompte d) => new()
    {
        Numero = d.Compte.Numero,
        Titulaire = d.Titulaire.NomComplet,
        Ligne = $"{VueFicheClient.LibelleCompte(d.Compte.Type)} · {d.Titulaire.NumeroClient}",
        Solde = Format.Francs(d.Compte.Solde),
        Empechement = d.Compte.Statut switch
        {
            StatutCompte.Bloque => "Ce compte est bloqué : aucun virement n'est possible avant son déblocage.",
            StatutCompte.Cloture => "Ce compte est clôturé : il n'accepte plus d'opération.",
            _ when d.Compte.Solde <= 0 => "Ce compte est vide : aucun virement n'est possible.",
            _ => null
        }
    };

    public static CompteChoixVue Choix(CompteResume c) => new(c.Titulaire,
        $"{c.Numero} · {VueFicheClient.LibelleCompte(c.Type)} · {Format.Francs(c.Solde)}", Adresse(c.Numero));

    public static ValidationVirement Valider(SaisieVirement s, DetailCompte source, Guid cle)
    {
        var erreurs = new Dictionary<string, string>();
        var destination = (s.Destination ?? "").Trim().ToUpperInvariant();
        if (destination.Length is 0 or > NumeroMax)
            erreurs[nameof(SaisieVirement.Destination)] = "Saisissez le numéro du compte à créditer.";
        else if (string.Equals(destination, source.Compte.Numero, StringComparison.OrdinalIgnoreCase))
            erreurs[nameof(SaisieVirement.Destination)] = "C'est le compte débité : saisissez un autre compte.";

        var beneficiaire = (s.Beneficiaire ?? "").Trim();
        if (beneficiaire.Length is 0 or > BeneficiaireMax)
            erreurs[nameof(SaisieVirement.Beneficiaire)] = "Saisissez le nom du titulaire du compte à créditer.";

        var montant = Format.LireFrancs(s.Montant);
        if (montant is null or <= 0)
            erreurs[nameof(SaisieVirement.Montant)] = "Saisissez un montant en francs, sans décimales.";
        else if (montant > source.Compte.Solde)
            erreurs[nameof(SaisieVirement.Montant)] = $"Solde insuffisant : {Format.Francs(source.Compte.Solde)} sur ce compte.";

        var libelle = (s.Libelle ?? "").Trim();
        if (libelle.Length is < LibelleMin or > LibelleMax)
            erreurs[nameof(SaisieVirement.Libelle)] = $"Le libellé doit faire entre {LibelleMin} et {LibelleMax} caractères.";

        return new ValidationVirement(erreurs.Count > 0 ? null
            : new DemandeVirement(cle, source.Compte.Id, source.Compte.Numero, destination, beneficiaire, montant!.Value, libelle), erreurs);
    }

    /// <summary>Montant dans un champ caché, relu par <see cref="Format.LireFrancs"/>.</summary>
    public static string Brut(decimal montant) => montant.ToString("0", CultureInfo.InvariantCulture);
}
