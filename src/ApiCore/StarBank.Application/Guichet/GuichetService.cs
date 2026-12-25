using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StarBank.Application.Abstractions;
using StarBank.Application.Common;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;
using StarBank.Domain.Exceptions;

namespace StarBank.Application.Guichet;

/// <summary>
/// Caisse du guichetier et opérations d'espèces. Sous le seuil de validation, le mouvement est immédiat (Executee) ;
/// au-delà, l'opération attend un comptable (EnAttente, aucun mouvement) et suit le circuit des quatre yeux.
/// Le seuil s'applique aussi au cumul du jour par compte et par sens, tous guichetiers confondus : fractionner un gros
/// retrait (ou dépôt) en plusieurs opérations sous le seuil ne l'évite pas.
/// </summary>
public class GuichetService(IStarBankDbContext db, IEmpreintePiece empreintes, IOptions<GuichetOptions> options, TimeProvider horloge)
{
    public const string CodeCaisseFermee = "CaisseFermee";
    public const string CodeCaisseDejaOuverte = "CaisseDejaOuverte";
    public const string CodeCaisseCloturee = "CaisseCloturee";
    public const string CodeAncienneCaisseOuverte = "AncienneCaisseOuverte";
    public const string CodeCleUtilisee = "CleUtilisee";
    public const string CodeCompteBloque = "CompteBloque";
    public const string CodePieceNonConforme = "PieceNonConforme";
    public const string CodeSoldeInsuffisant = "SoldeInsuffisant";

    public const int ComptesMax = 50;

    private GuichetOptions Regles => options.Value;

    // ---------- Jour de l'agence (UTC+1, fuseau fixe) ----------

    public DateOnly Aujourdhui() => Agence.Jour(Maintenant());

    /// <summary>Jour J = [J 00:00 UTC+1, J+1 00:00 UTC+1[, exprimé en UTC.</summary>
    private static (DateTime Debut, DateTime Fin) Bornes(DateOnly jour)
    {
        var debut = DateTime.SpecifyKind(jour.ToDateTime(TimeOnly.MinValue) - Agence.DecalageUtc, DateTimeKind.Utc);
        return (debut, debut.AddDays(1));
    }

    private DateTime Maintenant() => horloge.GetUtcNow().UtcDateTime;

    // ---------- Validation des requêtes (400) ----------

    public IReadOnlyList<(string Champ, string Message)> ValiderOuverture(OuvertureCaisseRequest req)
    {
        var erreurs = new List<(string, string)>();
        if (req.FondsOuverture < 0 || req.FondsOuverture > Regles.FondsMaximum || DecimalesEnTrop(req.FondsOuverture))
            erreurs.Add((nameof(req.FondsOuverture), $"Le fonds d'ouverture doit être compris entre 0 et {Regles.FondsMaximum.ToString("0.##", CultureInfo.InvariantCulture)}."));
        return erreurs;
    }

    /// <summary>Clôture tardive : le jour doit être lisible et le motif donné. Sans jour, ou avec celui d'aujourd'hui, le motif reste facultatif.</summary>
    public IReadOnlyList<(string Champ, string Message)> ValiderCloture(ClotureCaisseRequest req)
    {
        var erreurs = new List<(string, string)>();
        if (JourDemande(req) is not { } jour)
            erreurs.Add((nameof(req.Jour), "Le jour de la caisse doit être au format aaaa-mm-jj."));
        else if (jour < Aujourdhui() && !Motif.Valide(req.Motif))
            erreurs.Add((nameof(req.Motif), $"Un motif de {Motif.Min} à {Motif.Max} caractères est obligatoire pour clôturer la caisse d'un jour passé."));
        else if (Motif.Nettoyer(req.Motif)?.Length > Motif.Max)
            erreurs.Add((nameof(req.Motif), $"Le motif ne peut pas dépasser {Motif.Max} caractères."));
        return erreurs;
    }

    private DateOnly? JourDemande(ClotureCaisseRequest req) =>
        string.IsNullOrWhiteSpace(req.Jour) ? Aujourdhui()
        : DateOnly.TryParseExact(req.Jour.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var j) ? j : null;

    public IReadOnlyList<(string Champ, string Message)> ValiderOperation(OperationGuichetRequest req)
    {
        var erreurs = new List<(string, string)>();
        if (req.Cle == Guid.Empty)
            erreurs.Add((nameof(req.Cle), "La clé d'idempotence est obligatoire."));
        if (req.Sens is not (TypeTransaction.Depot or TypeTransaction.Retrait))
            erreurs.Add((nameof(req.Sens), "Le sens doit être Depot ou Retrait."));
        if (req.Montant < Regles.MontantMinimum || req.Montant > Regles.MontantMaximum || DecimalesEnTrop(req.Montant))
            erreurs.Add((nameof(req.Montant), $"Le montant doit être compris entre {Regles.MontantMinimum.ToString("0.##", CultureInfo.InvariantCulture)} et {Regles.MontantMaximum.ToString("0.##", CultureInfo.InvariantCulture)}."));

        if (Motif.Nettoyer(req.Motif)?.Length > Motif.Max)
            erreurs.Add((nameof(req.Motif), $"Le motif ne peut pas dépasser {Motif.Max} caractères."));
        else if (req.Montant > Regles.SeuilValidation && !Motif.Valide(req.Motif))
            erreurs.Add((nameof(req.Motif), $"Un motif de {Motif.Min} à {Motif.Max} caractères est obligatoire au-delà de {Regles.SeuilValidation.ToString("0.##", CultureInfo.InvariantCulture)}."));

        if (req.Sens == TypeTransaction.Retrait)
        {
            var numeroPiece = Texte.NumeroPiece(req.Piece?.Numero);
            if (req.Piece is null || req.Piece.Type is null || numeroPiece.Length == 0)
                erreurs.Add((nameof(req.Piece), "Le type et le numéro de la pièce d'identité sont obligatoires pour un retrait."));
            else if (numeroPiece.Length < Texte.PieceMin || numeroPiece.Length > Texte.PieceMax)
                erreurs.Add((nameof(req.Piece), $"Le numéro de pièce doit compter de {Texte.PieceMin} à {Texte.PieceMax} caractères."));
        }
        return erreurs;
    }

    private static bool DecimalesEnTrop(decimal valeur) => decimal.Round(valeur, 2) != valeur;

    // ---------- Caisse ----------

    public async Task<CaisseDto> ObtenirCaisseAsync(Guid guichetierId, DateOnly? jour, CancellationToken ct)
    {
        var j = jour ?? Aujourdhui();
        var caisse = await db.Caisses.AsNoTracking().FirstOrDefaultAsync(c => c.GuichetierId == guichetierId && c.Jour == j, ct);
        var dto = await VersDtoAsync(caisse, j, guichetierId, ct);
        dto.AncienneOuverte = (await AncienneOuverteAsync(guichetierId, ct))?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return dto;
    }

    /// <summary>Plus ancien jour passé dont la caisse de ce guichetier n'a jamais été clôturée.</summary>
    private Task<DateOnly?> AncienneOuverteAsync(Guid guichetierId, CancellationToken ct)
    {
        var jour = Aujourdhui();
        return db.Caisses.AsNoTracking()
            .Where(c => c.GuichetierId == guichetierId && c.Jour < jour && c.ClotureeLe == null)
            .MinAsync(c => (DateOnly?)c.Jour, ct);
    }

    public async Task<CaisseDto> OuvrirAsync(Guid guichetierId, OuvertureCaisseRequest req, CancellationToken ct)
    {
        var jour = Aujourdhui();
        if (await db.Caisses.AnyAsync(c => c.GuichetierId == guichetierId && c.Jour == jour, ct))
            throw CaisseDejaOuverte();
        if (await AncienneOuverteAsync(guichetierId, ct) is { } ancienne)
            throw new DomainException(
                $"Votre caisse du {ancienne.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} n'a pas été clôturée : clôturez-la avant d'en ouvrir une nouvelle.",
                CodeAncienneCaisseOuverte);

        var caisse = new Caisse
        {
            GuichetierId = guichetierId,
            Jour = jour,
            FondsOuverture = req.FondsOuverture,
            OuverteLe = Maintenant()
        };
        db.Caisses.Add(caisse);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Deux ouvertures simultanées : l'index unique (guichetier, jour) a refusé la seconde.
            db.Caisses.Entry(caisse).State = EntityState.Detached;
            if (await db.Caisses.AsNoTracking().AnyAsync(c => c.GuichetierId == guichetierId && c.Jour == jour, ct))
                throw CaisseDejaOuverte();
            throw;
        }
        return await VersDtoAsync(caisse, jour, guichetierId, ct);
    }

    /// <summary>Caisse du jour, ou d'un jour passé (clôture tardive) : l'écart se calcule sur les opérations du jour de la caisse.</summary>
    public async Task<CaisseDto> CloturerAsync(Guid guichetierId, ClotureCaisseRequest req, CancellationToken ct)
    {
        var jour = JourDemande(req)!.Value; // validé (400 si illisible) avant l'appel
        var caisse = await db.Caisses.FirstOrDefaultAsync(c => c.GuichetierId == guichetierId && c.Jour == jour, ct)
            ?? throw (jour == Aujourdhui() ? CaisseFermee() : new DomainException("Aucune caisse n'a été ouverte ce jour-là.", CodeCaisseFermee));
        if (caisse.EstCloturee) throw new DomainException("La caisse de ce jour est déjà clôturée.", CodeCaisseCloturee);

        // L'écart est figé à la clôture : les décisions de la comptabilité prises ensuite ne le font pas bouger.
        var (debut, fin) = Bornes(jour);
        var operations = await db.Transactions.AsNoTracking()
            .Where(t => t.EmployeId == guichetierId && t.DateOperation >= debut && t.DateOperation < fin
                        && (t.Type == TypeTransaction.Depot || t.Type == TypeTransaction.Retrait))
            .Select(t => new { t.Type, t.Statut, t.Montant })
            .ToListAsync(ct);
        decimal Somme(TypeTransaction sens, Func<StatutTransaction, bool> statuts) =>
            operations.Where(o => o.Type == sens && statuts(o.Statut)).Sum(o => o.Montant);
        static bool Encaissee(StatutTransaction s) => s is StatutTransaction.Executee or StatutTransaction.Validee;
        var attendues = caisse.FondsOuverture
            + Somme(TypeTransaction.Depot, Encaissee) - Somme(TypeTransaction.Retrait, Encaissee)
            + Somme(TypeTransaction.Depot, s => s == StatutTransaction.EnAttente);

        caisse.Cloturer(req.EspecesComptees, attendues, Maintenant());
        await db.SaveChangesAsync(ct); // jeton xmin : une opération simultanée fait échouer l'un des deux (409)
        return await VersDtoAsync(caisse, jour, guichetierId, ct);
    }

    private async Task<CaisseDto> VersDtoAsync(Caisse? caisse, DateOnly jour, Guid guichetierId, CancellationToken ct)
    {
        var (debut, fin) = Bornes(jour);
        var lignes = await db.Transactions.AsNoTracking()
            .Where(t => t.EmployeId == guichetierId && t.DateOperation >= debut && t.DateOperation < fin
                        && (t.Type == TypeTransaction.Depot || t.Type == TypeTransaction.Retrait))
            .OrderByDescending(t => t.DateOperation)
            .Select(t => new
            {
                t.Reference, t.CompteSource!.NumeroCompte, Client = t.CompteSource.Client!, t.Type, t.Montant,
                t.Statut, t.DateOperation, t.DecideLe, t.MotifSaisie, t.MotifDecision
            })
            .ToListAsync(ct);

        return new CaisseDto
        {
            Jour = jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Statut = caisse is null ? StatutCaisse.NonOuverte : caisse.EstCloturee ? StatutCaisse.Cloturee : StatutCaisse.Ouverte,
            FondsOuverture = caisse?.FondsOuverture ?? 0m,
            OuverteLe = caisse is null ? null : Utc(caisse.OuverteLe),
            ClotureeLe = caisse?.ClotureeLe is { } c ? Utc(c) : null,
            EspecesComptees = caisse?.EspecesComptees,
            EspecesAttenduesCloture = caisse?.EspecesAttenduesCloture,
            Operations = lignes.Select(l => new OperationCaisseDto
            {
                Reference = l.Reference,
                NumeroCompte = l.NumeroCompte,
                Titulaire = Titulaire(l.Client),
                Sens = l.Type,
                Montant = l.Montant,
                Statut = l.Statut,
                SaisieLe = Utc(l.DateOperation),
                DecideLe = l.DecideLe is { } d ? Utc(d) : null,
                Motif = l.MotifSaisie,
                MotifRejet = l.Statut == StatutTransaction.Rejetee ? l.MotifDecision : null
            }).ToList()
        };
    }

    // ---------- Comptes ----------

    public async Task<ComptesGuichetDto> ChercherComptesAsync(string? q, CancellationToken ct)
    {
        var recherche = Texte.PourRecherche(q);
        var requete = db.Comptes.AsNoTracking().AsQueryable();
        if (recherche.Length > 0)
            requete = requete.Where(c => c.NumeroCompte.ToLower().Contains(recherche) || c.Client!.NomRecherche.Contains(recherche));

        var comptes = await requete.OrderBy(c => c.NumeroCompte).Take(ComptesMax).Include(c => c.Client).ToListAsync(ct);
        return new ComptesGuichetDto { Elements = comptes.Select(VersDto).ToList() };
    }

    public async Task<CompteGuichetDto> ObtenirCompteAsync(string numero, CancellationToken ct)
    {
        numero = numero.Trim();
        return VersDto(await db.Comptes.AsNoTracking().Include(c => c.Client).FirstOrDefaultAsync(c => c.NumeroCompte == numero, ct)
            ?? throw new NotFoundException("Compte", numero));
    }

    private static CompteGuichetDto VersDto(Compte c) => new()
    {
        NumeroCompte = c.NumeroCompte,
        Titulaire = Titulaire(c.Client!),
        Type = c.Type,
        Solde = c.Solde,
        Bloque = c.Bloque,
        TypePiece = c.Client!.PieceFin is null ? null : c.Client.TypePiece,
        PieceFin = c.Client.PieceFin,
        DepotInitialAttendu = c.DepotInitialAttendu
    };

    /// <summary>« Prénom Nom », ou le nom seul (raison sociale) pour un client professionnel.</summary>
    private static string Titulaire(Client c) =>
        c.Type == TypeClient.Professionnel ? c.Nom : $"{c.Prenom} {c.Nom}";

    // ---------- Opération ----------

    /// <summary>Le résultat, et vrai si l'opération vient d'être créée (201) ; faux pour le rejeu d'une clé déjà vue (200).</summary>
    public async Task<(ResultatOperationDto Resultat, bool Creee)> OperationAsync(
        Guid guichetierId, OperationGuichetRequest req, CancellationToken ct)
    {
        var sens = req.Sens!.Value; // validé (400 si absent) avant l'appel
        // 1. Clé déjà vue : même résultat ; clé d'un autre employé : refus.
        if (await TrouverParCleAsync(req.Cle, ct) is { } existante)
            return (await RejeuAsync(existante, guichetierId, req, ct), false);

        // 2. Caisse du jour ouverte et non clôturée.
        var jour = Aujourdhui();
        var caisse = await db.Caisses.FirstOrDefaultAsync(c => c.GuichetierId == guichetierId && c.Jour == jour, ct);
        if (caisse is null || caisse.EstCloturee) throw CaisseFermee();

        // 3. Compte.
        var numero = req.NumeroCompte.Trim();
        var compte = await db.Comptes.Include(c => c.Client).FirstOrDefaultAsync(c => c.NumeroCompte == numero, ct)
            ?? throw new NotFoundException("Compte", numero);
        if (compte.Bloque)
            throw new DomainException($"Le compte {compte.NumeroCompte} est bloqué.", CodeCompteBloque);

        // 4. Retrait : la pièce doit être celle du titulaire (type ET empreinte).
        if (sens == TypeTransaction.Retrait)
        {
            var client = compte.Client!;
            var presentee = Texte.NumeroPiece(req.Piece!.Numero);
            var conforme = client.TypePiece == req.Piece.Type && client.PieceEmpreinte is { } empreinte
                           && empreintes.Correspond(presentee, empreinte);
            if (!conforme)
                throw new DomainException("Pièce non conforme ou non enregistrée.", CodePieceNonConforme);

            // 5. Solde, contrôlé aussi au-delà du seuil.
            if (req.Montant > compte.Solde)
                throw new DomainException($"Solde insuffisant sur le compte {compte.NumeroCompte}.", CodeSoldeInsuffisant);
        }

        // 6. Exécution immédiate sous le seuil, montant seul et cumul du jour sur ce compte dans ce sens ; au-delà, en attente
        // sans mouvement. Deux opérations simultanées sous le seuil sur le même compte touchent toutes deux sa ligne (jeton
        // xmin) : la seconde échoue (409) et, renvoyée, voit le cumul de la première.
        var maintenant = Maintenant();
        var motif = Motif.Nettoyer(req.Motif);
        var cumulJour = await CumulDuJourAsync(compte.Id, sens, jour, ct);
        var parCumul = req.Montant <= Regles.SeuilValidation && cumulJour + req.Montant > Regles.SeuilValidation;
        var libelle = sens == TypeTransaction.Depot ? "Dépôt d'espèces" : "Retrait d'espèces";
        var transaction = new Transaction
        {
            Reference = Generateur.ReferenceTransaction(maintenant),
            Type = sens,
            Montant = req.Montant,
            Libelle = parCumul ? $"{libelle} · {LibelleCumul}" : libelle,
            DateOperation = maintenant,
            CompteSourceId = compte.Id,
            EmployeId = guichetierId,
            CleIdempotence = req.Cle,
            CaisseId = caisse.Id,
            MotifSaisie = motif
        };
        if (req.Montant <= Regles.SeuilValidation && !parCumul)
        {
            transaction.Executer(maintenant);
            if (sens == TypeTransaction.Depot)
            {
                compte.Crediter(req.Montant);
                compte.DepotInitialAttendu = null; // le dépôt au guichet honore l'attente d'ouverture
            }
            else compte.Debiter(req.Montant);
        }
        db.Transactions.Add(transaction);

        // Toucher la ligne de la caisse (jeton xmin) : une clôture simultanée fait échouer la seconde écriture (409).
        caisse.NoterOperation(maintenant);
        db.Caisses.Entry(caisse).Property(c => c.DerniereOperationLe).IsModified = true;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Deux envois simultanés avec la même clé : le second relit le premier. Sous le seuil, PostgreSQL exécute
            // d'abord l'UPDATE du compte (jeton xmin) : le second échoue alors en DbUpdateConcurrencyException et non
            // sur l'index unique ; les deux cas sont donc rattrapés. Sans clé déjà enregistrée : vrai conflit (409) ou erreur.
            db.Transactions.Entry(transaction).State = EntityState.Detached;
            db.Comptes.Entry(compte).State = EntityState.Detached;
            db.Caisses.Entry(caisse).State = EntityState.Detached;
            if (await TrouverParCleAsync(req.Cle, ct) is { } premiere)
                return (await RejeuAsync(premiere, guichetierId, req, ct), false);
            throw;
        }

        return (new ResultatOperationDto { Reference = transaction.Reference, Statut = transaction.Statut, NouveauSolde = compte.Solde }, true);
    }

    /// <summary>Complément du libellé quand c'est le cumul du jour, et non le montant seul, qui dépasse le seuil (montré au comptable).</summary>
    public const string LibelleCumul = "cumul du jour au-delà du seuil";

    /// <summary>
    /// Espèces déjà remises ou retirées aujourd'hui (jour de l'agence) sur ce compte dans ce sens, par tous les guichetiers :
    /// opérations exécutées, validées ou en attente. Une opération rejetée ne compte pas.
    /// </summary>
    private async Task<decimal> CumulDuJourAsync(Guid compteId, TypeTransaction sens, DateOnly jour, CancellationToken ct)
    {
        var (debut, fin) = Bornes(jour);
        return await db.Transactions.AsNoTracking()
            .Where(t => t.CompteSourceId == compteId && t.Type == sens && t.DateOperation >= debut && t.DateOperation < fin
                        && (t.Statut == StatutTransaction.Executee || t.Statut == StatutTransaction.Validee
                            || t.Statut == StatutTransaction.EnAttente))
            .SumAsync(t => t.Montant, ct);
    }

    private Task<Transaction?> TrouverParCleAsync(Guid cle, CancellationToken ct) =>
        db.Transactions.AsNoTracking().Include(t => t.CompteSource).FirstOrDefaultAsync(t => t.CleIdempotence == cle, ct);

    private async Task<ResultatOperationDto> RejeuAsync(Transaction transaction, Guid guichetierId, OperationGuichetRequest req, CancellationToken ct)
    {
        if (transaction.EmployeId != guichetierId)
            throw new DomainException("Cette clé d'idempotence est déjà utilisée par une autre opération.", CodeCleUtilisee);
        // Même clé, autre contenu (compte, sens, montant ou motif) : ce n'est pas un rejeu.
        if (transaction.CompteSource?.NumeroCompte != req.NumeroCompte.Trim() || transaction.Type != req.Sens
            || transaction.Montant != req.Montant || !string.Equals(transaction.MotifSaisie, Motif.Nettoyer(req.Motif), StringComparison.Ordinal))
            throw new DomainException("Cette clé a déjà servi pour une autre opération.", CodeCleUtilisee);
        var solde = await db.Comptes.AsNoTracking().Where(c => c.Id == transaction.CompteSourceId).Select(c => c.Solde).FirstAsync(ct);
        return new ResultatOperationDto { Reference = transaction.Reference, Statut = transaction.Statut, NouveauSolde = solde };
    }

    private static DomainException CaisseFermee() =>
        new("Aucune caisse ouverte aujourd'hui : ouvrez votre caisse avant toute opération.", CodeCaisseFermee);

    private static DomainException CaisseDejaOuverte() =>
        new("Une caisse a déjà été ouverte aujourd'hui : elle ne se rouvre pas le même jour.", CodeCaisseDejaOuverte);

    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
}
