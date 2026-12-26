using System.Globalization;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Conseil.ApiCore;
using StarBank.BackOffice.Conseil.Clients;

namespace StarBank.BackOffice.Conseil.Ouvertures;

public sealed record LigneOuvertureVue(
    Guid Id, string Nom, string Reference, string Ligne, string Coordonnees, string UrlCreer, string UrlRefuser);

/// <summary>Écran « Demandes d'ouverture », déjà mis en forme.</summary>
public sealed class VueOuvertures
{
    public IReadOnlyList<LigneOuvertureVue> Demandes { get; init; } = [];
    public string Titre { get; init; } = "Demandes en attente";

    /// <summary>Rempli quand la liste ne montre pas tout.</summary>
    public string? Suite { get; init; }
    public string? MessageErreur { get; init; }
    public string? ReferenceIncident { get; init; }

    public bool EnErreur => MessageErreur is not null;

    public static VueOuvertures Depuis(OuverturesEnAttente o, DateTimeOffset maintenant) => new()
    {
        Titre = o.Total switch { 0 => "Demandes en attente", 1 => "1 demande en attente", var n => $"{Format.Entier(n)} demandes en attente" },
        Suite = o.Total > o.Demandes.Count
            ? $"Les {o.Demandes.Count} plus anciennes sont affichées. Les suivantes apparaîtront au fur et à mesure."
            : null,
        Demandes = o.Demandes.Select(d => new LigneOuvertureVue(d.Id, d.Civilite is { } c ? $"{c} {d.NomComplet}" : d.NomComplet, d.Reference,
            $"Reçue {Format.Quand(d.Recue, maintenant)} · {d.Ville}"
            + (d.DateNaissance is { } n ? $" · né(e) le {n.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture)}" : ""),
            $"{Telephone(d.Telephone)} · {d.Email}",
            $"{LiensConseil.NouveauClient}?demande={d.Id}", $"{LiensConseil.Ouvertures}?refuser={d.Id}")).ToList()
    };

    public static VueOuvertures Erreur(ApiCoreException e, string reference) =>
        new() { MessageErreur = VueFicheClient.MessageErreur(e), ReferenceIncident = reference };

    /// <summary>
    /// Le site n'envoie que des chiffres : « 2290197454512 » ou « 0197454512 ». Un numéro béninois est présenté comme dans une
    /// fiche ; un autre reste tel quel, et le conseiller le corrige avec le client.
    /// </summary>
    public static string Telephone(string chiffres) =>
        VueNouveauClient.NormaliserTelephone(chiffres.StartsWith("229", StringComparison.Ordinal) ? "+" + chiffres : chiffres) ?? chiffres;
}
