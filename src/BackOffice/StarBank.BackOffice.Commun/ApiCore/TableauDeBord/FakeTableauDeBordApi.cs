using System.Net;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Commun.ApiCore.Auth;

namespace StarBank.BackOffice.Commun.ApiCore.TableauDeBord;

/// <summary>
/// Données de la maquette Tableau-de-bord.dc.html, recalées sur la date du jour.
/// ApiCore:Demo:EtatTableauDeBord = « vide » ou « erreur » simule les autres états de la maquette.
/// </summary>
public sealed class FakeTableauDeBordApi(IOptions<DemoOptions> demo, TimeProvider horloge) : ITableauDeBordApi
{
    public static readonly Guid ClientBello = Guid.Parse("3b0d6c1e-0000-4000-8000-000000000245");
    public static readonly Guid ClientHouenou = Guid.Parse("3b0d6c1e-0000-4000-8000-000000000231");

    private static readonly TimeSpan HeureAgence = TimeSpan.FromHours(1);

    // Encours en millions de FCFA, du plus ancien au plus récent (maquette).
    private static readonly decimal[] Mensuel = [352.4m, 366.1m, 361.0m, 378.5m, 389.2m, 396.2m, 412.8m];
    private static readonly decimal[] Annuel = [210.4m, 268.9m, 315.0m, 352.7m, 388.1m, 412.8m];

    public Task<TableauDeBordConseiller> LireAsync(Guid conseillerId, PeriodeTableau periode, EchelleEncours echelle, CancellationToken ct)
    {
        var maintenant = horloge.GetUtcNow().ToOffset(HeureAgence);
        var etat = demo.Value.EtatTableauDeBord?.Trim().ToLowerInvariant();

        if (etat == "erreur")
            throw new ApiCoreException(HttpStatusCode.ServiceUnavailable, "API Core indisponible (simulation).");
        if (etat == "vide")
            return Task.FromResult(new TableauDeBordConseiller(maintenant, 0, 0, 0, 0, 0, 0, 0, 0, [], [], []));

        var (variation, nouveaux, precedents, ouverts, epargne) = periode switch
        {
            PeriodeTableau.Trimestre => (9.1m, 31, 27, 44, 26),
            PeriodeTableau.Annee => (6.4m, 87, 74, 131, 70),
            _ => (4.2m, 12, 9, 18, 11)
        };

        return Task.FromResult(new TableauDeBordConseiller(
            maintenant,
            Clients: 248,
            Encours: 412_800_000m,
            VariationEncoursPourcent: variation,
            NouveauxClients: nouveaux,
            NouveauxClientsPeriodePrecedente: precedents,
            ComptesOuverts: ouverts,
            ComptesEpargneOuverts: epargne,
            AccesEnLigneActifs: 191,
            SerieEncours: Serie(DateOnly.FromDateTime(maintenant.DateTime), echelle),
            Taches:
            [
                new(TypeTache.DemandesAccesEnLigne, "3 demandes d'accès en ligne", "Plus ancienne : il y a 2 jours", null),
                new(TypeTache.DepotAConfirmer, "Dépôt à confirmer · CPT-0126", "Koffi Dossou · 250 000 F", null),
                new(TypeTache.PieceExpiree, "Pièce d'identité expirée", "Rachidatou Bello · depuis le 01/12", ClientBello),
                new(TypeTache.RendezVous, "Rendez-vous à 15:30", "Akpédjé Houénou · projet immobilier", ClientHouenou),
            ],
            Activites:
            [
                Activite(maintenant, "Akpédjé Houénou", "Virement reçu", "CPT-0091", 150_000m, SensOperation.Credit, StatutOperation.Validee, 13, 2),
                Activite(maintenant, "Koffi Dossou", "Ouverture de compte épargne", "CPT-0126", 250_000m, SensOperation.Neutre, StatutOperation.EnAttente, 12, 41),
                Activite(maintenant, "Établissements Commerciaux et Agricoles Houngbédji-Adjovi & Fils SARL (succursale de Porto-Novo)",
                    "Remise de chèques multiples avec justificatifs complémentaires demandés par la conformité", "CPT-0074", 3_480_000m, SensOperation.Credit, StatutOperation.EnAttente, 11, 15),
                Activite(maintenant, "Rachidatou Bello", "Demande d'accès en ligne", null, null, SensOperation.Neutre, StatutOperation.Rejetee, 10, 52),
                Activite(maintenant, "Sèna Agbokou", "Retrait au guichet", "CPT-0103", 45_000m, SensOperation.Debit, StatutOperation.Validee, 9, 30),
                Activite(maintenant, "Nafissatou Saka", "Dépôt en espèces", "CPT-0088", 60_000m, SensOperation.Credit, StatutOperation.Validee, 8, 47),
            ]));
    }

    private static IReadOnlyList<PointEncours> Serie(DateOnly aujourdhui, EchelleEncours echelle)
    {
        var valeurs = echelle == EchelleEncours.Annuel ? Annuel : Mensuel;
        var points = new List<PointEncours>(valeurs.Length);
        for (var i = 0; i < valeurs.Length; i++)
        {
            var recul = valeurs.Length - 1 - i;
            var enCours = recul == 0;
            var date = echelle == EchelleEncours.Annuel
                ? (enCours ? aujourdhui : new DateOnly(aujourdhui.Year - recul, 12, 31))
                : (enCours ? aujourdhui : FinDeMois(aujourdhui.AddMonths(-recul)));
            points.Add(new PointEncours(date, valeurs[i] * 1_000_000m, enCours));
        }
        return points;
    }

    private static DateOnly FinDeMois(DateOnly d) => new(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));

    private static ActiviteRecente Activite(DateTimeOffset jour, string client, string operation, string? compte,
        decimal? montant, SensOperation sens, StatutOperation statut, int heure, int minute) =>
        new(client, operation, compte, montant, sens, statut,
            new DateTimeOffset(jour.Year, jour.Month, jour.Day, heure, minute, 0, jour.Offset));
}
