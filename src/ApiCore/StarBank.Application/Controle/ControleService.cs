using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Guichet;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Controle;

/// <summary>
/// Contrôle interne. Tout mouvement d'argent laisse une transaction : le solde d'un compte doit donc être égal à la somme
/// de ses opérations exécutées ou validées. Un solde faux vient d'une erreur du programme ou d'une écriture directe en base ;
/// il se corrige, il ne s'explique pas. Un écart de caisse, lui, reçoit l'explication d'un comptable.
/// </summary>
public partial class ControleService(IStarBankDbContext db, ILogger<ControleService> journal, TimeProvider horloge)
{
    public const int SoldesMax = 200;
    public const string CodeQuatreYeux = "QuatreYeux";
    public const string CodeCaisseDuJour = "CaisseDuJour";

    /// <summary>Durée d'affichage d'un écart une fois expliqué ; l'audit le garde ensuite.</summary>
    private const int JoursExpliques = 31;

    /// <summary>Heure de l'agence à partir de laquelle le contrôle automatique du jour peut se faire.</summary>
    public const int HeureControle = 6;

    private DateTime Maintenant() => horloge.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Comptes dont le solde diffère de leurs opérations. Une seule requête : solde et opérations sont lus au même instant,
    /// une opération enregistrée pendant le contrôle ne crée pas de faux écart.
    /// </summary>
    public static IQueryable<SoldeFauxDto> SoldesFaux(IStarBankDbContext db) =>
        db.Comptes.AsNoTracking()
            .Select(c => new
            {
                Compte = c,
                Calcule = c.TransactionsSortantes
                              .Where(t => t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee)
                              .Sum(t => t.Type == TypeTransaction.Depot ? t.Montant : -t.Montant)
                          + c.TransactionsEntrantes
                              .Where(t => t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee)
                              .Sum(t => t.Montant)
            })
            .Where(x => x.Compte.Solde != x.Calcule)
            .OrderBy(x => x.Compte.NumeroCompte)
            .Select(x => new SoldeFauxDto
            {
                NumeroCompte = x.Compte.NumeroCompte,
                Client = x.Compte.Client!.Type == TypeClient.Professionnel
                    ? x.Compte.Client.Nom
                    : x.Compte.Client.Prenom + " " + x.Compte.Client.Nom,
                Solde = x.Compte.Solde,
                SoldeCalcule = x.Calcule
            });

    public async Task<ControleInterneDto> LireAsync(CancellationToken ct)
    {
        var maintenant = Maintenant();
        var aujourdhui = Agence.Jour(maintenant);
        var depuis = maintenant.AddDays(-JoursExpliques);

        var faux = await SoldesFaux(db).ToListAsync(ct);
        var caisses = await db.Caisses.AsNoTracking()
            .Where(c => (c.ClotureeLe == null && c.Jour < aujourdhui)
                        || (c.ClotureeLe != null && c.EspecesComptees != c.EspecesAttenduesCloture
                            && (c.EcartExpliqueLe == null || c.EcartExpliqueLe >= depuis)))
            .Select(c => new
            {
                c.Id, c.Jour, Guichetier = c.Guichetier!.Login, c.ClotureeLe, c.EspecesAttenduesCloture, c.EspecesComptees,
                ClotureePar = c.ClotureePar!.Login, c.EcartMotif, ExpliquePar = c.EcartExpliquePar!.Login, c.EcartExpliqueLe
            })
            .ToListAsync(ct);
        var dernier = await db.ControlesSoldes.AsNoTracking().OrderByDescending(c => c.Jour).FirstOrDefaultAsync(ct);

        return new ControleInterneDto
        {
            VerifieLe = maintenant,
            Comptes = await db.Comptes.CountAsync(ct),
            NombreSoldesFaux = faux.Count,
            SoldesFaux = faux.Take(SoldesMax).ToList(),
            DernierControle = dernier is null ? null : new ControleAutomatiqueDto
            {
                FaitLe = Utc(dernier.FaitLe), Comptes = dernier.Comptes, SoldesFaux = dernier.SoldesFaux
            },
            Caisses = caisses
                .Select(c => new CaisseControleeDto
                {
                    Id = c.Id,
                    Jour = c.Jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Guichetier = c.Guichetier,
                    Etat = c.ClotureeLe is null ? EtatCaisseControlee.NonCloturee
                        : c.EcartExpliqueLe is null ? EtatCaisseControlee.AExpliquer : EtatCaisseControlee.Expliquee,
                    EspecesAttendues = c.EspecesAttenduesCloture,
                    EspecesComptees = c.EspecesComptees,
                    ClotureePar = c.ClotureePar,
                    Motif = c.EcartMotif,
                    ExpliquePar = c.ExpliquePar,
                    ExpliqueLe = c.EcartExpliqueLe is { } le ? Utc(le) : null
                })
                .OrderBy(c => c.Etat == EtatCaisseControlee.Expliquee)
                .ThenByDescending(c => c.Jour, StringComparer.Ordinal).ThenBy(c => c.Guichetier, StringComparer.Ordinal)
                .ToList()
        };
    }

    public async Task<PointsAControlerDto> CompterAsync(CancellationToken ct)
    {
        var aujourdhui = Agence.Jour(Maintenant());
        return new PointsAControlerDto
        {
            SoldesFaux = await db.ControlesSoldes.OrderByDescending(c => c.Jour).Select(c => c.SoldesFaux).FirstOrDefaultAsync(ct),
            Caisses = await db.Caisses.CountAsync(c => (c.ClotureeLe == null && c.Jour < aujourdhui)
                || (c.ClotureeLe != null && c.EspecesComptees != c.EspecesAttenduesCloture && c.EcartExpliqueLe == null), ct)
        };
    }

    /// <summary>Explication d'un écart de caisse, une seule fois, jamais par le guichetier de cette caisse ni par le comptable qui a compté à sa place.</summary>
    public async Task ExpliquerAsync(Guid caisseId, Guid comptableId, string motif, CancellationToken ct)
    {
        var caisse = await db.Caisses.FirstOrDefaultAsync(c => c.Id == caisseId, ct) ?? throw new NotFoundException("Caisse", caisseId);
        if (caisse.GuichetierId == comptableId)
            throw new DomainException("Vous ne pouvez pas expliquer l'écart de votre propre caisse.", CodeQuatreYeux);
        if (caisse.ClotureeParId == comptableId)
            throw new DomainException("Vous avez compté cette caisse : son écart doit être expliqué par une autre personne.", CodeQuatreYeux);
        caisse.ExpliquerEcart(comptableId, motif, Maintenant());
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Clôture la caisse d'un jour passé, laissée ouverte par un guichetier absent. Celle du jour reste à son guichetier, qui peut
    /// encore s'en servir. Si le compte n'est pas juste, l'écart attend l'explication d'une autre personne.
    /// </summary>
    public async Task CloturerPourAbsentAsync(Guid caisseId, Guid comptableId, decimal comptees, CancellationToken ct)
    {
        var caisse = await db.Caisses.FirstOrDefaultAsync(c => c.Id == caisseId, ct) ?? throw new NotFoundException("Caisse", caisseId);
        if (caisse.GuichetierId == comptableId)
            throw new DomainException("C'est votre propre caisse : clôturez-la depuis le guichet.", CodeQuatreYeux);
        if (caisse.Jour >= Agence.Jour(Maintenant()))
            throw new DomainException("La caisse du jour se clôture au guichet. Vous pourrez la clôturer demain si elle est restée ouverte.", CodeCaisseDuJour);
        caisse.CloturerPourAbsent(comptableId, comptees, await EspecesAttendues.CalculerAsync(db, caisse, ct), Maintenant());
        await db.SaveChangesAsync(ct); // jeton xmin : le guichetier qui clôture au même instant fait échouer l'un des deux (409)
    }

    /// <summary>Contrôle automatique : une fois par jour de l'agence, à partir de 6 h. Rend faux s'il n'y avait rien à faire.</summary>
    public async Task<bool> ControlerLeJourAsync(CancellationToken ct)
    {
        var maintenant = Maintenant();
        var jour = Agence.Jour(maintenant);
        if (maintenant.Add(Agence.DecalageUtc).Hour < HeureControle || await db.ControlesSoldes.AnyAsync(c => c.Jour == jour, ct)) return false;

        var controle = new ControleSoldes
        {
            Jour = jour,
            FaitLe = maintenant,
            Comptes = await db.Comptes.CountAsync(ct),
            SoldesFaux = await SoldesFaux(db).CountAsync(ct)
        };
        db.ControlesSoldes.Add(controle);
        await db.SaveChangesAsync(ct);

        if (controle.SoldesFaux > 0) SoldesFauxTrouves(jour, controle.SoldesFaux, controle.Comptes);
        else SoldesJustes(jour, controle.Comptes);
        return true;
    }

    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    [LoggerMessage(Level = LogLevel.Error, Message = "Contrôle du {Jour} : {SoldesFaux} solde(s) faux sur {Comptes} compte(s). Détail dans le contrôle interne de la comptabilité.")]
    private partial void SoldesFauxTrouves(DateOnly jour, int soldesFaux, int comptes);

    [LoggerMessage(Level = LogLevel.Information, Message = "Contrôle du {Jour} : {Comptes} compte(s), tous les soldes sont justes.")]
    private partial void SoldesJustes(DateOnly jour, int comptes);
}
