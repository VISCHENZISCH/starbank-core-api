using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Conseil;
using StarBank.Application.Guichet;
using StarBank.Application.Transactions;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Comptes;

public class CompteService(IStarBankDbContext db, IOptions<GuichetOptions> options, TimeProvider horloge)
{
    public const string CodeCleUtilisee = "CleUtilisee";
    public const string CodeTypeCompteIncoherent = "TypeCompteIncoherent";
    public const string CodeCompteSourceInvalide = "CompteSourceInvalide";
    public const string CodeCompteBloque = "CompteBloque";
    public const string CodeSoldeInsuffisant = "SoldeInsuffisant";
    public const string CodeDeviseDifferente = "DeviseDifferente";
    /// <summary>409 : le compte est déjà dans l'état demandé (bloqué ou débloqué).</summary>
    public const string CodeSansEffet = "SansEffet";

    /// <summary>Comptes visibles dans la portée : tous, ou ceux des clients du conseiller.</summary>
    private static IQueryable<Compte> DansPortee(IQueryable<Compte> q, Portee portee)
    {
        var conseiller = portee.ConseillerId;
        return portee.ToutLeMonde ? q : q.Where(c => c.Client!.ConseillerId == conseiller);
    }

    public async Task<CompteDto> ObtenirAsync(Portee portee, Guid id, CancellationToken ct) =>
        CompteDto.From(await DansPortee(db.Comptes.AsNoTracking(), portee).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Compte", id));

    /// <summary>
    /// Ouvre un compte pour un client du portefeuille (404 sinon). Avec une clé d'idempotence déjà vue, renvoie le compte
    /// ouvert la première fois (Cree = false) ; même clé et autre contenu : CleUtilisee. Dépôt en espèces : compte à 0 et dépôt attendu
    /// au guichet. Dépôt par virement : transaction Virement saisie tout de suite, exécutée sous le seuil de validation, sinon en attente d'un comptable.
    /// </summary>
    public async Task<(CompteDto Compte, bool Cree)> OuvrirAsync(
        OuvrirCompteRequest req, Portee portee, Guid employeId, Guid? cle, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == req.ClientId && (tous || c.ConseillerId == conseiller), ct)
            ?? throw new NotFoundException("Client", req.ClientId);

        if (cle is { } k && await TrouverParCleAsync(k, ct) is { } existant)
            return (Rejouer(existant, req), false);

        if (!client.Actif)
            throw new DomainException("Impossible d'ouvrir un compte pour un client inactif.");
        var type = req.Type!.Value; // validé (400 si absent) avant l'appel
        if (type == TypeCompte.Professionnel && client.Type != TypeClient.Professionnel)
            throw new DomainException("Un compte professionnel est réservé à un client professionnel.", CodeTypeCompteIncoherent);

        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var compte = new Compte
        {
            NumeroCompte = Generateur.NumeroCompte(),
            Type = type,
            Devise = req.Devise,
            ClientId = client.Id,
            Intitule = req.Intitule.Trim(),
            Justificatif = string.IsNullOrWhiteSpace(req.Justificatif) ? null : req.Justificatif.Trim(),
            DateOuverture = maintenant,
            CleCreation = cle
        };
        db.Comptes.Add(compte);

        Transaction? virement = null;
        if (req.Origine == OrigineDepot.Virement)
        {
            var numeroSource = req.CompteSource!.Trim();
            var source = await db.Comptes.FirstOrDefaultAsync(c => c.NumeroCompte == numeroSource && c.ClientId == client.Id, ct);
            if (source is null || source.Type == TypeCompte.Epargne)
                throw new DomainException("Le compte à débiter n'est pas un compte courant de ce client.", CodeCompteSourceInvalide);
            if (source.Bloque)
                throw new DomainException($"Le compte {source.NumeroCompte} est bloqué.", CodeCompteBloque);
            if (source.Devise != req.Devise)
                throw new DomainException("Virement entre devises différentes non pris en charge.", CodeDeviseDifferente);
            if (source.Solde < req.DepotInitial)
                throw new DomainException($"Solde insuffisant sur le compte {source.NumeroCompte}.", CodeSoldeInsuffisant);

            virement = new Transaction
            {
                Reference = Generateur.ReferenceTransaction(maintenant),
                Type = TypeTransaction.Virement,
                Montant = req.DepotInitial,
                Libelle = $"Dépôt initial du compte {compte.NumeroCompte}",
                DateOperation = maintenant,
                CompteSource = source,
                CompteDestination = compte,
                EmployeId = employeId,
                MotifSaisie = req.Motif.Trim()
            };
            if (req.DepotInitial <= options.Value.SeuilValidation)
            {
                virement.Executer(maintenant);
                source.Debiter(req.DepotInitial);
                compte.Crediter(req.DepotInitial);
            }
            db.Transactions.Add(virement);
        }
        else
        {
            compte.DepotInitialAttendu = req.DepotInitial;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (cle is { } cleDejaVue)
        {
            // Deux envois simultanés avec la même clé : le second reçoit le compte du premier.
            foreach (var entree in db.ChangeTracker.Entries().ToList()) entree.State = EntityState.Detached;
            if (await TrouverParCleAsync(cleDejaVue, ct) is { } premier) return (Rejouer(premier, req), false);
            throw;
        }

        var dto = CompteDto.From(compte);
        if (virement is not null)
        {
            dto.ReferenceVirement = virement.Reference;
            dto.StatutVirement = virement.Statut;
        }
        return (dto, true);
    }

    private Task<Compte?> TrouverParCleAsync(Guid cle, CancellationToken ct) =>
        db.Comptes.AsNoTracking().FirstOrDefaultAsync(c => c.CleCreation == cle, ct);

    private static CompteDto Rejouer(Compte existant, OuvrirCompteRequest req)
    {
        if (existant.ClientId != req.ClientId || existant.Type != req.Type || existant.Intitule != req.Intitule.Trim())
            throw new DomainException("Cette clé a déjà servi pour l'ouverture d'un autre compte.", CodeCleUtilisee);
        return CompteDto.From(existant);
    }

    public Task<CompteDto> BloquerAsync(Portee portee, Guid id, CancellationToken ct) => DefinirBlocageAsync(portee, id, true, ct);
    public Task<CompteDto> DebloquerAsync(Portee portee, Guid id, CancellationToken ct) => DefinirBlocageAsync(portee, id, false, ct);

    private async Task<CompteDto> DefinirBlocageAsync(Portee portee, Guid id, bool bloque, CancellationToken ct)
    {
        var compte = await DansPortee(db.Comptes, portee).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Compte", id);
        if (compte.Bloque == bloque)
            throw new ConflitMetierException(CodeSansEffet, bloque ? "Ce compte est déjà bloqué." : "Ce compte n'est pas bloqué.");
        compte.Bloque = bloque;
        await db.SaveChangesAsync(ct);
        return CompteDto.From(compte);
    }

    public const int TransactionsParDefaut = 50;
    public const int TransactionsMax = 200;

    /// <summary>Une page de l'historique du compte (source ou destination), les plus récentes d'abord : jamais tout l'historique d'un coup.</summary>
    public async Task<TransactionListeDto> ListerTransactionsAsync(Portee portee, Guid id, int page, int taille, CancellationToken ct)
    {
        if (!await DansPortee(db.Comptes, portee).AnyAsync(c => c.Id == id, ct))
            throw new NotFoundException("Compte", id);

        var requete = db.Transactions.AsNoTracking().Where(t => t.CompteSourceId == id || t.CompteDestinationId == id);
        var transactions = await requete.OrderByDescending(t => t.DateOperation).ThenByDescending(t => t.Id)
            .Skip(Pagination.Decalage(page, taille)).Take(taille).ToListAsync(ct);
        return new TransactionListeDto
        {
            Total = await requete.CountAsync(ct),
            Page = page,
            Taille = taille,
            Elements = transactions.Select(TransactionDto.From).ToList()
        };
    }
}
