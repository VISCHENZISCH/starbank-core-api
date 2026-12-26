using StarBank.Domain.Common;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StarBank.Application.Abstractions;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Application.Portail;

/// <summary>
/// Relie l'API à db-portail, toujours depuis l'API : le portail, exposé à Internet, n'a aucun chemin vers elle.
/// Vers le portail : les clients qui ont un accès en ligne, leurs comptes et leurs opérations exécutées. Vers l'API : les
/// demandes d'ouverture et les dates de connexion. Chaque passage compare les deux bases et n'écrit que les différences :
/// un passage interrompu ou en double se rattrape au suivant, sans repère à tenir.
/// </summary>
public partial class CoreSync(
    IStarBankDbContext coeur, IPortailDbContext portail, IOuvreurTransaction transactions, ILogger<CoreSync> journal, TimeProvider horloge)
{
    /// <summary>Demandes relevées par passage, et demandes en attente au-delà desquelles le relevé s'arrête (site inondé).</summary>
    public const int DemandesParPassage = 100;
    public const int DemandesEnAttenteMax = 1000;

    /// <summary>Une demande relevée reste ce temps au portail : un second envoi du même formulaire y retrouve sa référence.</summary>
    public static readonly TimeSpan GardeDemande = TimeSpan.FromHours(1);

    private const int ClientsParLot = 50;

    private DateTime Maintenant() => horloge.GetUtcNow().UtcDateTime;
    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
    private static DateTime? Utc(DateTime? d) => d is { } v ? Utc(v) : null;

    // ---------- Vers le portail ----------

    /// <summary>
    /// Met la copie à jour. Les lignes sont peu nombreuses (seuls les clients qui ont un accès) et les opérations, qui ne
    /// changent jamais une fois exécutées, sont comparées par leur nombre : seuls les comptes qui diffèrent sont relus.
    /// </summary>
    public async Task PousserAsync(CancellationToken ct)
    {
        coeur.ChangeTracker.Clear();
        portail.ChangeTracker.Clear();

        // Un seul instantané : un solde copié correspond toujours aux opérations copiées avec lui.
        await using var instantane = await transactions.OuvrirAsync(IsolationLevel.RepeatableRead, ct);
        var le = Maintenant();

        var acces = await coeur.AccesEnLigne.AsNoTracking()
            .Select(a => new { a.ClientId, a.Etat, a.CodeEmpreinte, a.CodeExpireLe, a.Client!.NumeroClient, a.Client.Civilite, a.Client.Prenom, a.Client.Nom, a.Client.Actif })
            .ToListAsync(ct);
        var comptes = await coeur.Comptes.AsNoTracking().Where(c => c.Client!.Acces != null)
            .Select(c => new { c.Id, c.ClientId, c.NumeroCompte, c.Intitule, c.Type, c.Solde, c.Devise, c.Bloque }).ToListAsync(ct);
        var nombres = await CompterOperationsAsync(ct);

        var clientsPortail = await portail.Clients.ToDictionaryAsync(c => c.Id, ct);
        var comptesPortail = await portail.Comptes.ToDictionaryAsync(c => c.Id, ct);
        var nombresPortail = await portail.Operations.AsNoTracking().GroupBy(o => o.CompteId)
            .Select(g => new { g.Key, Nombre = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Nombre, ct);

        // L'API n'efface jamais un accès : un client inconnu ici vient d'une base restaurée. Il est fermé, pas supprimé.
        var connus = acces.Select(a => a.ClientId).ToHashSet();
        foreach (var orphelin in clientsPortail.Values.Where(c => !connus.Contains(c.Id)))
        {
            orphelin.Acces = EtatAcces.Gele;
            orphelin.CodeEmpreinte = null;
        }

        var comptesParClient = comptes.ToLookup(c => c.ClientId);
        foreach (var lot in acces.Chunk(ClientsParLot))
        {
            var aRelire = new List<Guid>();
            foreach (var a in lot)
            {
                if (!clientsPortail.TryGetValue(a.ClientId, out var c)) portail.Clients.Add(c = new ClientProjete { Id = a.ClientId });
                c.NumeroClient = a.NumeroClient;
                c.Civilite = a.Civilite;
                c.Prenom = a.Prenom;
                c.Nom = a.Nom;
                c.Acces = a.Actif ? a.Etat : EtatAcces.Gele;
                c.CodeEmpreinte = a.CodeEmpreinte;
                c.CodeExpireLe = Utc(a.CodeExpireLe);

                foreach (var x in comptesParClient[a.ClientId])
                {
                    if (!comptesPortail.TryGetValue(x.Id, out var p)) portail.Comptes.Add(p = new CompteProjete { Id = x.Id });
                    p.ClientId = x.ClientId;
                    p.Numero = x.NumeroCompte;
                    p.Intitule = x.Intitule.Length > 0 ? x.Intitule : "Compte"; // comptes ouverts avant les intitulés
                    p.Type = x.Type;
                    p.Solde = x.Solde;
                    p.Devise = x.Devise;
                    p.Bloque = x.Bloque;
                    if (nombres.GetValueOrDefault(x.Id) != nombresPortail.GetValueOrDefault(x.Id)) aRelire.Add(x.Id);
                }
            }
            if (aRelire.Count > 0) await RapprocherOperationsAsync(aRelire, ct);
            await portail.SaveChangesAsync(ct); // une seule transaction : le client ne voit jamais un solde sans son opération
        }

        var releve = await portail.Releves.FirstOrDefaultAsync(r => r.Id == Releve.Unique, ct);
        if (releve is null) portail.Releves.Add(releve = new Releve());
        releve.Le = le;
        await portail.SaveChangesAsync(ct);
    }

    private IQueryable<Transaction> Executees() =>
        coeur.Transactions.AsNoTracking().Where(t => t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee);

    /// <summary>Lignes attendues par compte : une par opération, au débit comme au crédit.</summary>
    private async Task<Dictionary<Guid, int>> CompterOperationsAsync(CancellationToken ct)
    {
        var sorties = await Executees().Where(t => t.CompteSource!.Client!.Acces != null)
            .GroupBy(t => t.CompteSourceId).Select(g => new { Id = g.Key, Nombre = g.Count() }).ToListAsync(ct);
        var entrees = await Executees().Where(t => t.CompteDestinationId != null && t.CompteDestination!.Client!.Acces != null)
            .GroupBy(t => t.CompteDestinationId!.Value).Select(g => new { Id = g.Key, Nombre = g.Count() }).ToListAsync(ct);
        return sorties.Concat(entrees).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Sum(x => x.Nombre));
    }

    private async Task RapprocherOperationsAsync(List<Guid> comptes, CancellationToken ct)
    {
        var lues = await Executees()
            .Where(t => comptes.Contains(t.CompteSourceId) || (t.CompteDestinationId != null && comptes.Contains(t.CompteDestinationId.Value)))
            .Select(t => new { t.Id, t.Reference, t.Libelle, t.Type, t.Montant, t.Statut, t.DateOperation, t.DecideLe, t.CompteSourceId, t.CompteDestinationId })
            .ToListAsync(ct);
        var presentes = (await portail.Operations.Where(o => comptes.Contains(o.CompteId)).ToListAsync(ct))
            .ToDictionary(o => (o.TransactionId, o.CompteId));

        foreach (var t in lues)
        {
            var date = Utc(t.Statut == StatutTransaction.Validee ? t.DecideLe ?? t.DateOperation : t.DateOperation);
            Noter(t.CompteSourceId, t.Type == TypeTransaction.Depot ? t.Montant : -t.Montant);
            if (t.CompteDestinationId is { } destination) Noter(destination, t.Montant);

            void Noter(Guid compte, decimal montant)
            {
                if (!comptes.Contains(compte) || presentes.Remove((t.Id, compte))) return;
                portail.Operations.Add(new OperationProjetee
                {
                    TransactionId = t.Id, CompteId = compte, Reference = t.Reference, Libelle = t.Libelle, Type = t.Type, Montant = montant, Date = date
                });
            }
        }
        portail.Operations.RemoveRange(presentes.Values); // inconnues ici : base restaurée
    }

    // ---------- Vers l'API ----------

    /// <summary>Reporte la dernière connexion et la double authentification des clients.</summary>
    public async Task ReleverConnexionsAsync(CancellationToken ct)
    {
        coeur.ChangeTracker.Clear();
        var connexions = await portail.Connexions.AsNoTracking().ToDictionaryAsync(c => c.ClientId, ct);
        var acces = await coeur.AccesEnLigne.AsNoTracking()
            .Select(a => new { a.ClientId, a.DerniereConnexion, a.DoubleAuthentification }).ToListAsync(ct);
        foreach (var a in acces)
        {
            if (!connexions.TryGetValue(a.ClientId, out var c)) continue;
            var derniere = Utc(c.DerniereConnexion ?? a.DerniereConnexion);
            if (derniere == Utc(a.DerniereConnexion) && c.TwoFactorEnabled == a.DoubleAuthentification) continue;

            var ligne = await coeur.AccesEnLigne.FirstAsync(x => x.ClientId == a.ClientId, ct);
            ligne.DerniereConnexion = derniere;
            ligne.DoubleAuthentification = c.TwoFactorEnabled;
            try { await coeur.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { coeur.ChangeTracker.Clear(); } // accès modifié au même instant : au passage suivant
        }
    }

    /// <summary>
    /// Enregistre les nouvelles demandes d'ouverture, puis efface du portail celles relevées depuis une heure. L'ordre compte :
    /// d'abord chez nous, ensuite la marque au portail. Un arrêt entre les deux fait relire la demande, jamais la perdre.
    /// </summary>
    public async Task ReleverDemandesAsync(CancellationToken ct)
    {
        coeur.ChangeTracker.Clear();
        portail.ChangeTracker.Clear();
        var maintenant = Maintenant();

        var place = DemandesEnAttenteMax - await coeur.DemandesOuverture.CountAsync(d => d.Statut == StatutOuverture.EnAttente, ct);
        if (place <= 0) TropDeDemandes(DemandesEnAttenteMax);
        else
        {
            var deposees = await portail.Ouvertures.Where(o => o.ReleveeLe == null)
                .OrderBy(o => o.RecueLe).Take(Math.Min(place, DemandesParPassage)).ToListAsync(ct);
            if (deposees.Count > 0)
            {
                var ids = deposees.Select(o => o.Id).ToList();
                var connues = await coeur.DemandesOuverture.Where(d => ids.Contains(d.Id)).Select(d => d.Id).ToListAsync(ct);
                foreach (var o in deposees)
                {
                    o.ReleveeLe = maintenant;
                    if (connues.Contains(o.Id)) continue;
                    // Le portail a déjà contrôlé la saisie ; il est exposé, l'API ne le croit pas sur parole.
                    if (!Acceptable(o, maintenant)) DemandeEcartee(o.Id);
                    else coeur.DemandesOuverture.Add(new DemandeOuverture
                    {
                        Id = o.Id, Reference = o.Reference, Pays = o.Pays, Civilite = o.Civilite, Prenom = o.Prenom, Nom = o.Nom, DateNaissance = o.DateNaissance,
                        Email = o.Courriel, Telephone = o.Telephone, Ville = o.Ville, VersionAccords = o.VersionAccords, RecueLe = Utc(o.RecueLe)
                    });
                }
                await coeur.SaveChangesAsync(ct);
                await portail.SaveChangesAsync(ct);
            }
        }

        var limite = maintenant - GardeDemande;
        var aEffacer = await portail.Ouvertures.Where(o => o.ReleveeLe != null && o.ReleveeLe <= limite).ToListAsync(ct);
        portail.Ouvertures.RemoveRange(aEffacer);
        await portail.SaveChangesAsync(ct);
    }

    private static bool Acceptable(OuvertureDeposee o, DateTime maintenant)
    {
        static bool Court(string texte, int max) => !string.IsNullOrWhiteSpace(texte) && texte.Length <= max && Texte.EstAffichable(texte);
        var jour = DateOnly.FromDateTime(maintenant);
        return Court(o.Reference, 20) && Court(o.Pays, 2) && Court(o.Prenom, 100) && Court(o.Nom, 100) && Court(o.Ville, 100)
            && Court(o.VersionAccords, 20) && Court(o.Courriel, 254) && o.Courriel.Contains('@')
            && Court(o.Telephone, 15) && o.Telephone.All(char.IsAsciiDigit)
            && o.DateNaissance <= jour.AddYears(-18) && o.DateNaissance >= jour.AddYears(-120);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Demande d'ouverture {Id} écartée : contenu refusé par l'API.")]
    private partial void DemandeEcartee(Guid id);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Maximum} demandes d'ouverture en attente : le relevé s'arrête tant qu'elles ne sont pas traitées.")]
    private partial void TropDeDemandes(int maximum);
}
