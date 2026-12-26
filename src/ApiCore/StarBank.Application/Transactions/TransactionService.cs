using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Application.Conseil;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Transactions;

/// <summary>
/// Cycle de vie : création (EnAttente, aucun mouvement de fonds) → validation (mouvements appliqués)
/// ou rejet (motif obligatoire).
/// </summary>
public class TransactionService(IStarBankDbContext db, TimeProvider horloge)
{
    public const string CodeDejaTraitee = "DejaTraitee";
    public const string CodeQuatreYeux = "QuatreYeux";
    public const string CodeVirementSeulement = "VirementSeulement";
    public const string CodeBeneficiaireInconnu = "BeneficiaireInconnu";
    public const string CodeCompteBloque = "CompteBloque";
    public const string CodeSoldeInsuffisant = "SoldeInsuffisant";
    public const string CodeCleUtilisee = "CleUtilisee";

    /// <summary>
    /// Lecture d'une transaction. Un conseiller (portée limitée) ne lit que celles dont le compte source ou destination
    /// appartient à un de ses clients : 404 sinon.
    /// </summary>
    public async Task<TransactionDto> ObtenirAsync(Guid id, Portee portee, CancellationToken ct)
    {
        var tous = portee.ToutLeMonde;
        var conseiller = portee.ConseillerId;
        return TransactionDto.From(await db.Transactions.AsNoTracking()
            .Where(t => tous
                || t.CompteSource!.Client!.ConseillerId == conseiller
                || (t.CompteDestination != null && t.CompteDestination.Client!.ConseillerId == conseiller))
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException("Transaction", id));
    }

    /// <summary>
    /// Saisie d'un virement. Les dépôts et retraits d'espèces passent par le guichet (caisse, seuil, pièce d'identité) :
    /// ici, 422 VirementSeulement. Un conseiller (portée limitée) ne saisit que depuis un compte source de son portefeuille
    /// (la destination peut être hors portefeuille : un bénéficiaire) : 404 sinon, sans révéler si le compte existe.
    /// Débiter le compte d'un autre portefeuille, même vers un client à soi, lui est donc refusé.
    /// Le compte crédité se donne par son identifiant, ou par son numéro et le nom de son titulaire. Solde et blocage sont vérifiés
    /// dès la saisie, puis de nouveau à la validation. Avec une clé déjà vue, le virement de la première fois est renvoyé.
    /// </summary>
    public async Task<TransactionDto> CreerAsync(NouvelleTransactionRequest req, Guid employeId, Portee portee, CancellationToken ct)
    {
        if (req.Type != TypeTransaction.Virement)
            throw new DomainException(
                "Seuls les virements se saisissent ici : les dépôts et retraits d'espèces passent par le guichet.", CodeVirementSeulement);

        var source = await db.Comptes.AsNoTracking().Include(c => c.Client).FirstOrDefaultAsync(c => c.Id == req.CompteSourceId, ct);

        // Compte source hors portefeuille : même réponse qu'un compte inconnu.
        if (source is null || !(portee.ToutLeMonde || source.Client?.ConseillerId == portee.ConseillerId))
            throw new NotFoundException("Compte", req.CompteSourceId);

        var destination = await DestinationAsync(req, ct);
        if (destination.Id == source.Id)
            throw new DomainException("Le compte destination doit être différent du compte source.");
        if (req.Cle is { } cle && await TrouverParCleAsync(cle, ct) is { } existante)
            return Rejouer(existante, req, employeId, destination.Id);
        if (source.Bloque)
            throw new DomainException($"Le compte {source.NumeroCompte} est bloqué.", CodeCompteBloque);
        if (destination.Bloque)
            throw new DomainException("Le compte du bénéficiaire est bloqué : il ne peut pas recevoir de virement.", CodeCompteBloque);
        if (req.Montant > source.Solde)
            throw new DomainException($"Solde insuffisant sur le compte {source.NumeroCompte}.", CodeSoldeInsuffisant);
        if (destination.Devise != source.Devise)
            throw new DomainException("Virement entre devises différentes non pris en charge.");

        var maintenant = horloge.GetUtcNow().UtcDateTime;
        var transaction = new Transaction
        {
            Reference = Generateur.ReferenceTransaction(maintenant),
            Type = TypeTransaction.Virement,
            Montant = req.Montant,
            Libelle = req.Libelle.Trim(),
            CompteSourceId = source.Id,
            CompteDestinationId = destination.Id,
            EmployeId = employeId,
            CleIdempotence = req.Cle,
            DateOperation = maintenant
        };
        db.Transactions.Add(transaction);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (req.Cle is not null)
        {
            // Deux envois simultanés avec la même clé : l'index unique a refusé le second, qui reçoit le virement du premier.
            db.Transactions.Entry(transaction).State = EntityState.Detached;
            if (await TrouverParCleAsync(req.Cle.Value, ct) is { } premiere) return Rejouer(premiere, req, employeId, destination.Id);
            throw;
        }
        return TransactionDto.From(transaction);
    }

    private async Task<Compte> DestinationAsync(NouvelleTransactionRequest req, CancellationToken ct)
    {
        if (req.CompteDestinationId is { } id)
            return await db.Comptes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException("Compte", id);
        if (string.IsNullOrWhiteSpace(req.NumeroCompteDestination))
            throw new DomainException("Un virement exige un compte destination.");

        var numero = req.NumeroCompteDestination.Trim().ToUpperInvariant();
        var compte = await db.Comptes.AsNoTracking().Include(c => c.Client).FirstOrDefaultAsync(c => c.NumeroCompte == numero, ct);
        // Même refus pour un numéro inconnu et pour un nom qui ne va pas avec : on ne révèle ni les comptes ni leurs titulaires.
        return compte is not null && NomCorrespond(req.NomBeneficiaire, compte.Client!)
            ? compte
            : throw new DomainException("Aucun compte ne correspond à ce numéro et à ce nom. Vérifiez les deux avec le client.", CodeBeneficiaireInconnu);
    }

    /// <summary>Tout le nom de famille (ou la raison sociale) est exigé, les prénoms sont facultatifs ; ordre, casse et accents ne comptent pas.</summary>
    public static bool NomCorrespond(string? saisi, Client client)
    {
        static HashSet<string> Mots(string? texte) =>
            [.. Texte.PourRecherche(texte).Split([' ', '-', '\'', '’', '.', ','], StringSplitOptions.RemoveEmptyEntries)];
        var donnes = Mots(saisi);
        var nom = Mots(client.Nom);
        return nom.Count > 0 && nom.IsSubsetOf(donnes) && donnes.IsSubsetOf(nom.Union(Mots(client.Prenom)));
    }

    private Task<Transaction?> TrouverParCleAsync(Guid cle, CancellationToken ct) =>
        db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.CleIdempotence == cle, ct);

    private static TransactionDto Rejouer(Transaction existante, NouvelleTransactionRequest req, Guid employeId, Guid destinationId) =>
        existante.EmployeId == employeId && existante.Type == TypeTransaction.Virement && existante.CompteSourceId == req.CompteSourceId
        && existante.CompteDestinationId == destinationId && existante.Montant == req.Montant && existante.Libelle == req.Libelle.Trim()
            ? TransactionDto.From(existante)
            : throw new DomainException("Cette clé a déjà servi pour une autre opération.", CodeCleUtilisee);

    public async Task<TransactionDto> ValiderAsync(Guid id, Guid validateurId, string? motif, CancellationToken ct)
    {
        var transaction = await db.Transactions
            .Include(t => t.CompteSource)
            .Include(t => t.CompteDestination)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException("Transaction", id);

        // Refus avant tout mouvement, avec un code que le back-office distingue ; les règles de
        // Transaction.Valider() restent le filet de sécurité du domaine.
        VerifierDecision(transaction, validateurId);
        transaction.Valider(validateurId, horloge.GetUtcNow().UtcDateTime, motif);

        var source = transaction.CompteSource!;
        switch (transaction.Type)
        {
            case TypeTransaction.Depot:
                source.Crediter(transaction.Montant);
                source.DepotInitialAttendu = null; // un dépôt validé honore l'attente d'ouverture
                break;
            case TypeTransaction.Retrait:
                source.Debiter(transaction.Montant);
                break;
            case TypeTransaction.Virement:
                source.Debiter(transaction.Montant);
                transaction.CompteDestination!.Crediter(transaction.Montant);
                break;
        }

        // Si une règle échoue plus haut, rien n'est enregistré : la transaction reste EnAttente.
        // Un conflit de concurrence (statut ou solde) remonte en DbUpdateConcurrencyException (409).
        await db.SaveChangesAsync(ct);
        return TransactionDto.From(transaction);
    }

    public async Task<TransactionDto> RejeterAsync(Guid id, RejeterTransactionRequest req, Guid validateurId, CancellationToken ct)
    {
        var transaction = await db.Transactions.FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new NotFoundException("Transaction", id);
        VerifierDecision(transaction, validateurId);
        transaction.Rejeter(validateurId, horloge.GetUtcNow().UtcDateTime, req.Motif);
        await db.SaveChangesAsync(ct);
        return TransactionDto.From(transaction);
    }

    /// <summary>« Déjà traitée » d'abord (message utile au second comptable), puis quatre yeux.</summary>
    private static void VerifierDecision(Transaction transaction, Guid decideurId)
    {
        if (transaction.Statut != StatutTransaction.EnAttente)
            throw new DomainException($"La transaction {transaction.Reference} a déjà été traitée ({transaction.Statut}).", CodeDejaTraitee);
        if (decideurId == transaction.EmployeId)
            throw new DomainException("Vous ne pouvez pas valider ni rejeter une opération que vous avez saisie.", CodeQuatreYeux);
    }

    // ---------- Lecture pour la comptabilité ----------

    /// <summary>Les transactions EnAttente, les plus anciennes d'abord : une seule requête, avec projection.</summary>
    public async Task<TransactionsEnAttenteDto> ListerEnAttenteAsync(CancellationToken ct)
    {
        var elements = await db.Transactions.AsNoTracking()
            .Where(t => t.Statut == StatutTransaction.EnAttente)
            .OrderBy(t => t.DateOperation).ThenBy(t => t.Reference)
            .Select(t => new TransactionEnAttenteDto
            {
                Id = t.Id,
                Reference = t.Reference,
                NumeroCompte = t.CompteSource!.NumeroCompte,
                Client = t.CompteSource!.Client!.Type == TypeClient.Professionnel
                    ? t.CompteSource!.Client!.Nom
                    : t.CompteSource!.Client!.Prenom + " " + t.CompteSource!.Client!.Nom,
                Type = t.Type,
                Montant = t.Montant,
                NumeroCompteDestination = t.CompteDestination != null ? t.CompteDestination.NumeroCompte : null,
                ClientDestination = t.CompteDestination == null ? null
                    : t.CompteDestination.Client!.Type == TypeClient.Professionnel
                        ? t.CompteDestination.Client.Nom
                        : t.CompteDestination.Client.Prenom + " " + t.CompteDestination.Client.Nom,
                Libelle = t.Libelle,
                MotifSaisie = t.MotifSaisie,
                SaisiePar = t.Employe!.Login,
                SaisieLe = t.DateOperation
            })
            .ToListAsync(ct);
        return new TransactionsEnAttenteDto { Elements = elements };
    }

    /// <summary>Une décision telle que la lit la comptabilité (projection SQL commune à la liste et au détail).</summary>
    private static readonly Expression<Func<Transaction, DecisionTransactionDto>> VersDecision = t => new DecisionTransactionDto
    {
        Id = t.Id,
        Reference = t.Reference,
        NumeroCompte = t.CompteSource!.NumeroCompte,
        Client = t.CompteSource!.Client!.Type == TypeClient.Professionnel
            ? t.CompteSource!.Client!.Nom
            : t.CompteSource!.Client!.Prenom + " " + t.CompteSource!.Client!.Nom,
        Type = t.Type,
        Montant = t.Montant,
        NumeroCompteDestination = t.CompteDestination != null ? t.CompteDestination.NumeroCompte : null,
        ClientDestination = t.CompteDestination == null ? null
            : t.CompteDestination.Client!.Type == TypeClient.Professionnel
                ? t.CompteDestination.Client.Nom
                : t.CompteDestination.Client.Prenom + " " + t.CompteDestination.Client.Nom,
        Libelle = t.Libelle,
        MotifSaisie = t.MotifSaisie,
        SaisiePar = t.Employe!.Login,
        SaisieLe = t.DateOperation,
        Statut = t.Statut,
        DecidePar = t.DecidePar!.Login,
        DecideLe = t.DecideLe!.Value,
        Motif = t.MotifDecision
    };

    /// <summary>
    /// Décisions dont DecideLe ∈ [depuis, jusqua[, les plus récentes d'abord. La période est filtrée en SQL
    /// (et bornée à 31 jours par le contrôleur) ; le résumé, la recherche q et la pagination se font ensuite en
    /// mémoire : le volume est borné par la période. Le résumé porte sur la période seule.
    /// </summary>
    public async Task<PageDecisionsDto> ListerDecisionsAsync(
        DateTime depuis, DateTime jusqua, StatutTransaction? statut, string? q, int page, int taille, CancellationToken ct)
    {
        var periode = await db.Transactions.AsNoTracking()
            .Where(t => t.DecideLe != null && t.DecideLe >= depuis && t.DecideLe < jusqua)
            .Select(VersDecision)
            .ToListAsync(ct);
        // Départage par référence : deux décisions à la même seconde gardent le même ordre d'une page à l'autre.
        periode = periode.OrderByDescending(d => d.DecideLe).ThenByDescending(d => d.Reference, StringComparer.Ordinal).ToList();

        var resume = new ResumeDecisionsDto
        {
            Decisions = periode.Count,
            Validees = periode.Count(d => d.Statut == StatutTransaction.Validee),
            Rejetees = periode.Count(d => d.Statut == StatutTransaction.Rejetee),
            MontantValide = periode.Where(d => d.Statut == StatutTransaction.Validee).Sum(d => d.Montant)
        };

        var recherche = Texte.PourRecherche(q);
        var filtrees = periode
            .Where(d => statut is null || d.Statut == statut)
            .Where(d => recherche.Length == 0
                || Texte.PourRecherche(d.Reference).Contains(recherche) || Texte.PourRecherche(d.NumeroCompte).Contains(recherche)
                || Texte.PourRecherche(d.Client).Contains(recherche) || Texte.PourRecherche(d.SaisiePar).Contains(recherche)
                || Texte.PourRecherche(d.DecidePar).Contains(recherche))
            .ToList();

        return new PageDecisionsDto
        {
            Elements = filtrees.Skip(Pagination.Decalage(page, taille)).Take(taille).ToList(),
            Total = filtrees.Count,
            Page = page,
            Taille = taille,
            Resume = resume
        };
    }

    /// <summary>Opérations du guichet exécutées sans validation sur [depuis, jusqua[, les plus récentes d'abord.</summary>
    public async Task<OperationsExecuteesDto> ListerExecuteesAsync(DateTime depuis, DateTime jusqua, CancellationToken ct)
    {
        var elements = await db.Transactions.AsNoTracking()
            .Where(t => t.Statut == StatutTransaction.Executee && t.DateOperation >= depuis && t.DateOperation < jusqua)
            .Select(t => new OperationExecuteeDto
            {
                Reference = t.Reference,
                NumeroCompte = t.CompteSource!.NumeroCompte,
                Client = t.CompteSource!.Client!.Type == TypeClient.Professionnel
                    ? t.CompteSource!.Client!.Nom
                    : t.CompteSource!.Client!.Prenom + " " + t.CompteSource!.Client!.Nom,
                Type = t.Type,
                Montant = t.Montant,
                SaisiePar = t.Employe!.Login,
                SaisieLe = t.DateOperation
            })
            .ToListAsync(ct);
        elements = elements.OrderByDescending(e => e.SaisieLe).ThenByDescending(e => e.Reference, StringComparer.Ordinal).ToList();

        return new OperationsExecuteesDto
        {
            Resume = new ResumeExecuteesDto
            {
                Depots = elements.Count(e => e.Type == TypeTransaction.Depot),
                MontantDepots = elements.Where(e => e.Type == TypeTransaction.Depot).Sum(e => e.Montant),
                Retraits = elements.Count(e => e.Type == TypeTransaction.Retrait),
                MontantRetraits = elements.Where(e => e.Type == TypeTransaction.Retrait).Sum(e => e.Montant)
            },
            Elements = elements
        };
    }

    /// <summary>La décision d'une transaction ; 404 si elle n'existe pas ou n'est pas encore décidée.</summary>
    public async Task<DecisionTransactionDto> ObtenirDecisionAsync(Guid id, CancellationToken ct) =>
        await db.Transactions.AsNoTracking()
            .Where(t => t.Id == id && t.DecideLe != null)
            .Select(VersDecision)
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Décision de la transaction", id);
}
