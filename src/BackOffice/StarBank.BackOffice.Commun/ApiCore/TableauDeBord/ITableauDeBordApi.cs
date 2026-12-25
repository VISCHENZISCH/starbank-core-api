namespace StarBank.BackOffice.Commun.ApiCore.TableauDeBord;

/// <summary>
/// Tableau de bord du conseiller : chiffres clés, encours, tâches du jour, activité récente.
/// Route de l'API Core : GET /api/conseillers/{id}/tableau-de-bord?periode=&amp;echelle= (implémentation HTTP : <see cref="HttpTableauDeBordApi"/> ;
/// l'administrateur passe l'identifiant nul pour tous les portefeuilles). L'API ne produit pas les tâches PieceExpiree ni RendezVous
/// (elle ne connaît ni date d'expiration de pièce ni rendez-vous) : seule l'implémentation factice les montre.
/// </summary>
public interface ITableauDeBordApi
{
    /// <exception cref="ApiCoreException">L'API Core ne répond pas ou renvoie une erreur.</exception>
    Task<TableauDeBordConseiller> LireAsync(Guid conseillerId, PeriodeTableau periode, EchelleEncours echelle, CancellationToken ct);
}

/// <summary>Période des chiffres clés (nouveaux clients, comptes ouverts, variation de l'encours).</summary>
public enum PeriodeTableau { Mois, Trimestre, Annee }

/// <summary>Échelle de l'histogramme d'encours : fin de chaque mois ou fin de chaque année.</summary>
public enum EchelleEncours { Mensuel, Annuel }

public sealed record TableauDeBordConseiller(
    DateTimeOffset AuDate,
    int Clients,
    decimal Encours,
    decimal VariationEncoursPourcent,
    int NouveauxClients,
    int NouveauxClientsPeriodePrecedente,
    int ComptesOuverts,
    int ComptesEpargneOuverts,
    int AccesEnLigneActifs,
    IReadOnlyList<PointEncours> SerieEncours,
    IReadOnlyList<TacheConseiller> Taches,
    IReadOnlyList<ActiviteRecente> Activites)
{
    /// <summary>Portefeuille sans client : le tableau de bord affiche son état « vide ».</summary>
    public bool EstVide => Clients == 0;
}

/// <summary>Encours du portefeuille à une date (fin de mois, fin d'année, ou aujourd'hui pour la période en cours).</summary>
public sealed record PointEncours(DateOnly Date, decimal Encours, bool EnCours);

public enum TypeTache { DemandesAccesEnLigne, DepotAConfirmer, PieceExpiree, RendezVous }

public sealed record TacheConseiller(TypeTache Type, string Titre, string Detail, Guid? ClientId);

public enum SensOperation { Credit, Debit, Neutre }

public enum StatutOperation { Validee, EnAttente, Rejetee }

public sealed record ActiviteRecente(
    string Client,
    string Operation,
    string? NumeroCompte,
    decimal? Montant,
    SensOperation Sens,
    StatutOperation Statut,
    DateTimeOffset Date);
