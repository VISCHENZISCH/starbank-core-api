using System.Globalization;
using StarBank.BackOffice.Commun.Composants;
using StarBank.BackOffice.Commun.Formatage;
using StarBank.BackOffice.Commun.Securite;
using StarBank.BackOffice.RH.ApiCore;

namespace StarBank.BackOffice.RH.Employes;

public sealed record InfoVue(string Terme, string Valeur, bool Mono = false);

public sealed record EvenementVue(string Action, string Meta, bool Sensible);

/// <summary>Fiche employé, déjà mise en forme : la vue ne calcule rien.</summary>
public sealed class VueFicheEmploye
{
    public const int MotifMin = 20;
    public const int MotifMax = 500;
    public const int EvenementsAffiches = 6;

    public required Guid Id { get; init; }
    public required string Nom { get; init; }
    public required string Initiales { get; init; }
    public required string Matricule { get; init; }
    public required string SousTitre { get; init; }
    public required (string Libelle, StatutPastille Statut) Statut { get; init; }
    public required bool Provisoire { get; init; }
    public required bool Actif { get; init; }
    public required IReadOnlyList<InfoVue> Informations { get; init; }
    public required IReadOnlyList<EvenementVue> Journal { get; init; }

    /// <summary>Raison pour laquelle l'employé connecté ne peut pas agir sur ce compte ; null s'il le peut.</summary>
    public required string? Interdit { get; init; }

    public string Url => LiensRH.FicheEmploye(Id);
    public bool PeutDesactiver => Interdit is null && Actif;
    public bool PeutReactiver => Interdit is null && !Actif;

    public string Adresse(DecisionEmploye d) => $"{Url}?decision={Code(d)}";

    public static string Code(DecisionEmploye d) => d == DecisionEmploye.Desactiver ? "desactiver" : "reactiver";

    public static DecisionEmploye? LireDecision(string? code) => code switch
    {
        "desactiver" => DecisionEmploye.Desactiver,
        "reactiver" => DecisionEmploye.Reactiver,
        _ => null
    };

    private static string Date(DateOnly d) => d.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);

    public static VueFicheEmploye Depuis(FicheEmploye f, AuteurRH auteur, DateTimeOffset maintenant)
    {
        var e = f.Employe;
        string? interdit = null;
        if (string.Equals(e.Login, auteur.Login, StringComparison.OrdinalIgnoreCase))
            interdit = "C'est votre propre compte : un autre employé de la RH doit le désactiver ou le réactiver.";
        else if (e.Role == RolesApi.Administrateur && !auteur.Administrateur)
            interdit = "Compte administrateur : seul un administrateur peut le désactiver ou le réactiver.";

        return new VueFicheEmploye
        {
            Id = e.Id,
            Nom = e.Nom,
            Initiales = Revendications.Initiales(e.Nom),
            Matricule = e.Matricule,
            SousTitre = RolesApi.Libelle(e.Role) + (f.EntreLe is { } entre ? $" · depuis {Format.Mois[entre.Month - 1]} {entre.Year}" : ""),
            Statut = VueEmployes.Statut(e),
            Provisoire = e.Actif && e.DoitChangerMotDePasse,
            Actif = e.Actif,
            Informations =
            [
                new("Matricule", e.Matricule, true),
                new("Identifiant de connexion", e.Login, true),
                new("Rôle", RolesApi.Libelle(e.Role)),
                new("Entré le", f.EntreLe is { } d ? Date(d) : "—"),
                new("Dernière connexion", e.DerniereConnexion is { } c ? Format.JourEtHeure(c, maintenant) : "jamais"),
                new("Mot de passe", e.DoitChangerMotDePasse ? "provisoire, à changer à la 1re connexion" : "choisi par l'employé"),
            ],
            Journal = f.Journal.Take(EvenementsAffiches)
                .Select(j => new EvenementVue(j.Action, $"{Format.JourEtHeure(j.Quand, maintenant)} · {j.Auteur}", j.Sensible)).ToList(),
            Interdit = interdit,
        };
    }

    public static string Toast(DecisionEmploye d, IssueChangementEmploye issue) => issue == IssueChangementEmploye.SansEffet
        ? "Aucun changement : le compte avait déjà été modifié."
        : d == DecisionEmploye.Desactiver
            ? "Compte désactivé · sessions coupées, motif enregistré dans le journal d'audit"
            : "Compte réactivé · motif enregistré dans le journal d'audit";
}
