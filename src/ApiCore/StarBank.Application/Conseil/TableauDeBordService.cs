using System.Globalization;
using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Domain.Common;
using StarBank.Domain.Enums;

namespace StarBank.Application.Conseil;

/// <summary>
/// Tableau de bord du conseiller : chiffres clés sur la période de l'agence (UTC+1), série d'encours reconstituée à rebours
/// depuis les soldes actuels et les mouvements, tâches et activité récente du portefeuille.
/// </summary>
public class TableauDeBordService(IStarBankDbContext db, MouvementsPortefeuille mouvements, TimeProvider horloge)
{
    public const int PointsMensuels = 12;
    public const int PointsAnnuels = 5;
    public const int ActivitesMax = 10;
    public const int DepotsAConfirmerMax = 5;

    private static readonly TimeSpan Decalage = Agence.DecalageUtc;

    public async Task<TableauDeBordDto> LireAsync(Portee portee, PeriodeTableau periode, EchelleEncours echelle, CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow();
        var local = maintenant.ToOffset(Decalage).DateTime;
        var aujourdhui = DateOnly.FromDateTime(local);
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;

        var (debutLocal, precedentLocal) = BornesPeriode(aujourdhui, periode);
        var debut = EnUtc(debutLocal);
        var precedent = EnUtc(precedentLocal);

        var clients = db.Clients.AsNoTracking().Where(c => tous || c.ConseillerId == conseiller);
        var comptes = db.Comptes.AsNoTracking().Where(c => tous || c.Client!.ConseillerId == conseiller);

        var encours = await comptes.SumAsync(c => (decimal?)c.Solde, ct) ?? 0m;
        var points = PointsDeSerie(aujourdhui, echelle);
        var depuis = points.Where(p => !p.EnCours).Select(p => p.Frontiere).Append(debut).Min();
        var lesMouvements = await mouvements.ListerAsync(portee, depuis, ct);

        var dto = new TableauDeBordDto
        {
            AuDate = maintenant.UtcDateTime,
            Clients = await clients.CountAsync(ct),
            Encours = encours,
            VariationEncoursPourcent = MouvementsPortefeuille.VariationPourcent(lesMouvements.Where(m => m.Date >= debut), encours),
            NouveauxClients = await clients.CountAsync(c => c.DateCreation >= debut, ct),
            NouveauxClientsPeriodePrecedente = await clients.CountAsync(c => c.DateCreation >= precedent && c.DateCreation < debut, ct),
            ComptesOuverts = await comptes.CountAsync(c => c.DateOuverture >= debut, ct),
            ComptesEpargneOuverts = await comptes.CountAsync(c => c.DateOuverture >= debut && c.Type == TypeCompte.Epargne, ct),
            AccesEnLigneActifs = await db.AccesEnLigne.AsNoTracking()
                .CountAsync(a => a.Etat == EtatAcces.Actif && (tous || a.Client!.ConseillerId == conseiller), ct),
            SerieEncours = points.Select(p => new PointEncoursDto
            {
                Date = p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                // Encours d'alors = encours actuel moins l'effet des mouvements postérieurs.
                Encours = p.EnCours ? encours : encours - lesMouvements.Where(m => m.Date >= p.Frontiere).Sum(m => m.Effet),
                EnCours = p.EnCours
            }).ToList()
        };
        dto.Taches = await TachesAsync(portee, aujourdhui, ct);
        dto.Activites = await ActivitesAsync(portee, ct);
        return dto;
    }

    // ---------- Périodes et série ----------

    private static DateTime EnUtc(DateTime local) => DateTime.SpecifyKind(local - Decalage, DateTimeKind.Utc);

    /// <summary>Début (heure locale de l'agence) de la période qui contient <paramref name="jour"/>, et début de la période précédente.</summary>
    private static (DateTime Debut, DateTime Precedent) BornesPeriode(DateOnly jour, PeriodeTableau periode)
    {
        var (mois, longueur) = periode switch
        {
            PeriodeTableau.Trimestre => ((jour.Month - 1) / 3 * 3 + 1, 3),
            PeriodeTableau.Annee => (1, 12),
            _ => (jour.Month, 1)
        };
        var debut = new DateTime(jour.Year, mois, 1);
        return (debut, debut.AddMonths(-longueur));
    }

    private sealed record Point(DateOnly Date, DateTime Frontiere, bool EnCours);

    /// <summary>
    /// Points de la série, du plus ancien au plus récent : fin de chaque mois (11 mois révolus) ou de chaque année (4 années révolues),
    /// puis aujourd'hui. <c>Frontiere</c> : premier instant (UTC) après le point, à partir duquel les mouvements sont retirés.
    /// </summary>
    private static List<Point> PointsDeSerie(DateOnly aujourdhui, EchelleEncours echelle)
    {
        var points = new List<Point>();
        var nombre = echelle == EchelleEncours.Annuel ? PointsAnnuels : PointsMensuels;
        for (var recul = nombre - 1; recul >= 1; recul--)
        {
            var debutSuivant = echelle == EchelleEncours.Annuel
                ? new DateTime(aujourdhui.Year - recul + 1, 1, 1)
                : new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddMonths(-recul + 1);
            points.Add(new Point(DateOnly.FromDateTime(debutSuivant.AddDays(-1)), EnUtc(debutSuivant), false));
        }
        points.Add(new Point(aujourdhui, EnUtc(aujourdhui.AddDays(1).ToDateTime(TimeOnly.MinValue)), true));
        return points;
    }

    // ---------- Tâches ----------

    private async Task<List<TacheDto>> TachesAsync(Portee portee, DateOnly aujourdhui, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        var taches = new List<TacheDto>();

        var demandes = db.DemandesAcces.AsNoTracking()
            .Where(d => d.Statut == StatutDemandeAcces.EnAttente && (tous || d.Client!.ConseillerId == conseiller));
        var nombre = await demandes.CountAsync(ct);
        if (nombre > 0)
        {
            var plusAncienne = Agence.Jour(await demandes.MinAsync(d => d.RecueLe, ct));
            var jours = Math.Max(0, aujourdhui.DayNumber - plusAncienne.DayNumber);
            taches.Add(new TacheDto
            {
                Type = TypeTache.DemandesAccesEnLigne,
                Titre = nombre == 1 ? "1 demande d'accès en ligne" : $"{nombre} demandes d'accès en ligne",
                Detail = jours switch { 0 => "Plus ancienne : aujourd'hui", 1 => "Plus ancienne : il y a 1 jour", _ => $"Plus ancienne : il y a {jours} jours" }
            });
        }

        var depots = await db.Comptes.AsNoTracking()
            .Where(c => c.DepotInitialAttendu != null && (tous || c.Client!.ConseillerId == conseiller))
            .OrderBy(c => c.DateOuverture).ThenBy(c => c.NumeroCompte).Take(DepotsAConfirmerMax)
            .Select(c => new { c.NumeroCompte, Montant = c.DepotInitialAttendu!.Value, c.ClientId, c.Client!.Prenom, c.Client.Nom, c.Client.Type })
            .ToListAsync(ct);
        taches.AddRange(depots.Select(d => new TacheDto
        {
            Type = TypeTache.DepotAConfirmer,
            Titre = $"Dépôt à confirmer · {d.NumeroCompte}",
            Detail = $"{NomClient(d.Prenom, d.Nom, d.Type)} · {Francs(d.Montant)}",
            ClientId = d.ClientId
        }));
        return taches;
    }

    // ---------- Activités ----------

    private async Task<List<ActiviteDto>> ActivitesAsync(Portee portee, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        var lignes = await db.Transactions.AsNoTracking()
            .Where(t => tous || t.CompteSource!.Client!.ConseillerId == conseiller
                        || (t.CompteDestination != null && t.CompteDestination.Client!.ConseillerId == conseiller))
            .OrderByDescending(t => t.DecideLe ?? t.DateOperation).ThenByDescending(t => t.Reference)
            .Take(ActivitesMax)
            .Select(t => new
            {
                t.Type, t.Montant, t.Statut,
                Date = t.DecideLe ?? t.DateOperation,
                SourceDuPortefeuille = tous || t.CompteSource!.Client!.ConseillerId == conseiller,
                DestinationDuPortefeuille = t.CompteDestination != null && (tous || t.CompteDestination.Client!.ConseillerId == conseiller),
                SourceClientId = t.CompteSource!.ClientId,
                DestinationClientId = t.CompteDestination == null ? (Guid?)null : t.CompteDestination.ClientId,
                SourceNumero = t.CompteSource.NumeroCompte,
                SourcePrenom = t.CompteSource.Client!.Prenom, SourceNom = t.CompteSource.Client.Nom, SourceType = t.CompteSource.Client.Type,
                DestinationNumero = t.CompteDestination == null ? null : t.CompteDestination.NumeroCompte,
                DestinationPrenom = t.CompteDestination == null ? null : t.CompteDestination.Client!.Prenom,
                DestinationNom = t.CompteDestination == null ? null : t.CompteDestination.Client!.Nom,
                DestinationType = t.CompteDestination == null ? (TypeClient?)null : t.CompteDestination.Client!.Type
            })
            .ToListAsync(ct);

        return lignes.Select(l =>
        {
            // Le compte « du client » est le compte source s'il est du portefeuille, sinon le compte destination. Un virement n'est
            // neutre qu'entre deux comptes du même client ; entre deux clients (même tous deux du portefeuille, ou dans la vue
            // de l'administrateur), il se lit du côté du client affiché : débit pour la source.
            var vueDeLaSource = l.SourceDuPortefeuille || !l.DestinationDuPortefeuille;
            var sens = l.Type switch
            {
                TypeTransaction.Depot => SensActivite.Credit,
                TypeTransaction.Retrait => SensActivite.Debit,
                _ when l.SourceClientId == l.DestinationClientId => SensActivite.Neutre,
                _ => vueDeLaSource ? SensActivite.Debit : SensActivite.Credit
            };
            return new ActiviteDto
            {
                Client = vueDeLaSource ? NomClient(l.SourcePrenom, l.SourceNom, l.SourceType) : NomClient(l.DestinationPrenom, l.DestinationNom!, l.DestinationType!.Value),
                Operation = l.Type switch { TypeTransaction.Depot => "Dépôt", TypeTransaction.Retrait => "Retrait", _ => "Virement" },
                NumeroCompte = vueDeLaSource ? l.SourceNumero : l.DestinationNumero!,
                Montant = l.Montant,
                Sens = sens,
                Statut = l.Statut switch
                {
                    StatutTransaction.EnAttente => StatutActivite.EnAttente,
                    StatutTransaction.Rejetee => StatutActivite.Rejetee,
                    _ => StatutActivite.Validee
                },
                Date = DateTime.SpecifyKind(l.Date, DateTimeKind.Utc)
            };
        }).ToList();
    }

    private static string NomClient(string? prenom, string nom, TypeClient type) =>
        type == TypeClient.Professionnel || string.IsNullOrWhiteSpace(prenom) ? nom : $"{prenom} {nom}";

    private static string Francs(decimal montant) => montant.ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ') + " F";
}
