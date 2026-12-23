using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Transactions;

/// <summary>Insère clients, comptes et transactions dans la base de test (hors HTTP).</summary>
internal static class BaseTransactions
{
    private static int _numero;

    public static async Task<Compte> AjouterCompteAsync(this UsineApi usine, string prenom, string nom, decimal solde = 1_000_000m)
    {
        var n = Interlocked.Increment(ref _numero);
        return await usine.BaseAsync(async db =>
        {
            var client = new Client
            {
                NumeroClient = $"CLI-{n:D4}", Prenom = prenom, Nom = nom, Email = $"c{n}@test.bj", Telephone = "0100000000"
            };
            var compte = new Compte { NumeroCompte = $"CPT-{n:D4}", Type = TypeCompte.Courant, Client = client };
            if (solde > 0) compte.Crediter(solde);
            db.Comptes.Add(compte);
            await db.SaveChangesAsync();
            return compte;
        });
    }

    /// <summary>Transaction EnAttente saisie par <paramref name="auteur"/>.</summary>
    public static Task<Transaction> AjouterTransactionAsync(this UsineApi usine, Compte source, Employe auteur,
        TypeTransaction type = TypeTransaction.Retrait, decimal montant = 100_000m, DateTime? saisieLe = null, Compte? destination = null) =>
        usine.BaseAsync(async db =>
        {
            var n = Interlocked.Increment(ref _numero);
            var transaction = new Transaction
            {
                Reference = $"TRX-{n:D5}", Type = type, Montant = montant, Libelle = "Test",
                DateOperation = saisieLe ?? usine.Horloge.GetUtcNow().UtcDateTime, CompteSourceId = source.Id,
                CompteDestinationId = destination?.Id, EmployeId = auteur.Id
            };
            db.Transactions.Add(transaction);
            await db.SaveChangesAsync();
            return transaction;
        });

    /// <summary>Transaction déjà décidée à la date donnée (sans mouvement de fonds : seule la décision compte ici).</summary>
    public static Task<Transaction> AjouterDecisionAsync(this UsineApi usine, Compte source, Employe auteur, Employe comptable,
        DateTime decideLe, bool validee = true, decimal montant = 100_000m, string? motif = null)
    {
        return usine.BaseAsync(async db =>
        {
            var n = Interlocked.Increment(ref _numero);
            var transaction = new Transaction
            {
                Reference = $"TRX-{n:D5}", Type = TypeTransaction.Retrait, Montant = montant, Libelle = "Test",
                DateOperation = decideLe.AddHours(-1), CompteSourceId = source.Id, EmployeId = auteur.Id
            };
            if (validee) transaction.Valider(comptable.Id, decideLe, motif);
            else transaction.Rejeter(comptable.Id, decideLe, motif ?? "Pièces justificatives manquantes au dossier.");
            db.Transactions.Add(transaction);
            await db.SaveChangesAsync();
            return transaction;
        });
    }
}
