using System.Security.Cryptography;
using StarBank.Portail.Demandes;
using StarBank.Portail.Donnees;
using StarBank.Portail.Identite;

namespace StarBank.Portail.Demo;

/// <summary>Clients inventés, gardés en mémoire : tout s'efface à l'arrêt.</summary>
public static class DonneesDemo
{
    public const string Client = "CLI-100001";
    public const string AutreClient = "CLI-100002";
    public const string ClientGele = "CLI-100003";
    public const string Code = "246810";

    /// <summary>Joue le rôle de la banque : accepte la demande tout de suite, ouvre un compte vide et tire les identifiants.</summary>
    public static IdentifiantsDemo AccepterDemande(PortailDbContext db, EmpreinteCode empreintes, DemandeOuverture demande, DateTime maintenant)
    {
        var numero = $"CLI-{RandomNumberGenerator.GetInt32(200_000, 1_000_000)}";
        var code = RandomNumberGenerator.GetString("0123456789", 6);
        var id = Guid.NewGuid();
        db.Clients.Add(new ClientProjete
        {
            Id = id, NumeroClient = numero, Civilite = demande.Civilite, Prenom = demande.Prenom, Nom = demande.Nom, Acces = EtatAcces.Actif,
            CodeEmpreinte = empreintes.Calculer(id, code), CodeExpireLe = maintenant.AddDays(1)
        });
        db.Comptes.Add(new CompteProjete
        {
            Id = Guid.NewGuid(), ClientId = id, Numero = $"CPT-{numero[4..]}", Intitule = "Compte principal"
        });
        return new(numero, code);
    }

    public static async Task SemerAsync(PortailDbContext db, EmpreinteCode empreintes, DateTime maintenant)
    {
        if (db.Clients.Any()) return;
        db.Releves.Add(new Releve { Le = maintenant });
        Guid Ajouter(string numero, Civilite civilite, string prenom, string nom, EtatAcces acces)
        {
            var id = Guid.NewGuid();
            db.Clients.Add(new ClientProjete
            {
                Id = id, NumeroClient = numero, Civilite = civilite, Prenom = prenom, Nom = nom, Acces = acces,
                CodeEmpreinte = empreintes.Calculer(id, Code), CodeExpireLe = maintenant.AddDays(1)
            });
            return id;
        }
        void Compte(Guid client, string numero, string intitule, TypeCompte type, params (string Libelle, TypeOperation Type, decimal Montant)[] operations)
        {
            var id = Guid.NewGuid();
            db.Comptes.Add(new CompteProjete
            {
                Id = id, ClientId = client, Numero = numero, Intitule = intitule, Type = type,
                Solde = operations.Sum(o => o.Montant)
            });
            for (var i = 0; i < operations.Length; i++)
                db.Operations.Add(new OperationProjetee
                {
                    TransactionId = Guid.NewGuid(), CompteId = id, Reference = $"TX-{numero[4..]}-{i + 1:D3}",
                    Libelle = operations[i].Libelle, Type = operations[i].Type, Montant = operations[i].Montant,
                    Date = maintenant.AddDays(-3 * (operations.Length - i)).AddHours(-i % 7)
                });
        }

        var awa = Ajouter(Client, Civilite.Madame, "Awa", "Houénou", EtatAcces.Actif);
        Compte(awa, "CPT-0102", "Compte courant", TypeCompte.Courant,
            [("Dépôt au guichet", TypeOperation.Depot, 850_000m),
             .. Enumerable.Range(1, 12).SelectMany(m => new[]
             {
                 ($"Virement reçu, salaire {m}", TypeOperation.Virement, 320_000m),
                 ($"Virement émis, loyer {m}", TypeOperation.Virement, -90_000m)
             }),
             ("Retrait au guichet", TypeOperation.Retrait, -150_000m)]);
        Compte(awa, "CPT-0103", "Épargne Horizon", TypeCompte.Epargne, ("Dépôt au guichet", TypeOperation.Depot, 1_200_000m));

        var serge = Ajouter(AutreClient, Civilite.Monsieur, "Serge", "Tossou", EtatAcces.Actif);
        Compte(serge, "CPT-0200", "Compte courant", TypeCompte.Courant, ("Dépôt au guichet", TypeOperation.Depot, 75_000m));
        Ajouter(ClientGele, Civilite.Madame, "Mariam", "Zinsou", EtatAcces.Gele);
        await db.SaveChangesAsync();
    }
}
