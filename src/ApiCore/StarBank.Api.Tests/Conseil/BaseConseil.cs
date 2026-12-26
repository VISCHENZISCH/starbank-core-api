using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Application.Abstractions;
using StarBank.Application.Courriels;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Conseil;

/// <summary>E-mails de test : garde ce qui serait parti, pour vérifier que le code n'est nulle part ailleurs.</summary>
internal sealed class CourrielCapture : IEnvoiCourriel
{
    public List<(string Adresse, string Sujet, string Message)> Envoyes { get; } = [];

    /// <summary>Vrai : le prochain envoi échoue (serveur d'e-mails indisponible), puis les envois reprennent.</summary>
    public bool EchouerAuProchainEnvoi { get; set; }

    public Task EnvoyerAsync(string adresse, string sujet, string message, CancellationToken ct)
    {
        if (EchouerAuProchainEnvoi)
        {
            EchouerAuProchainEnvoi = false;
            throw new InvalidOperationException("Serveur d'e-mails indisponible (test).");
        }
        lock (Envoyes) Envoyes.Add((adresse, sujet, message));
        return Task.CompletedTask;
    }

    /// <summary>Le code du dernier e-mail.</summary>
    public string DernierCode()
    {
        lock (Envoyes)
            return Regex.Match(Envoyes[^1].Message, "Code d'activation : ([0-9]{6})").Groups[1].Value;
    }
}

/// <summary>Contexte du module Conseil : deux conseillers (A et B), un administrateur, un guichetier, un comptable, le tout connecté.</summary>
internal sealed class ContexteConseil : IAsyncDisposable
{
    private static int _numero;

    public required UsineApi Usine { get; init; }
    public required CourrielCapture Courriels { get; init; }
    public required Employe A { get; init; }
    public required Employe B { get; init; }
    public required Employe Admin { get; init; }
    public required Employe Guichetier { get; init; }
    public required Employe Comptable { get; init; }
    public required HttpClient ConseilA { get; init; }
    public required HttpClient ConseilB { get; init; }
    public required HttpClient AdminHttp { get; init; }
    public required HttpClient Guichet { get; init; }
    public required HttpClient Compta { get; init; }

    public static async Task<ContexteConseil> CreerAsync(Action<UsineApi>? reglage = null)
    {
        var courriels = new CourrielCapture();
        var usine = new UsineApi
        {
            ServicesSupplementaires = s =>
            {
                s.RemoveAll<IEnvoiCourriel>();
                s.AddSingleton<IEnvoiCourriel>(courriels);
            }
        };
        reglage?.Invoke(usine);
        var a = await usine.AjouterEmployeAsync("conseil.a", Role.Conseiller, e => e.Nom = "Awa Conseil");
        var b = await usine.AjouterEmployeAsync("conseil.b", Role.Conseiller, e => e.Nom = "Bako Conseil");
        var admin = await usine.AjouterEmployeAsync("admin.01", Role.Administrateur);
        var guichetier = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        var comptable = await usine.AjouterEmployeAsync("compta.01", Role.Comptable);
        return new ContexteConseil
        {
            Usine = usine, Courriels = courriels, A = a, B = b, Admin = admin, Guichetier = guichetier, Comptable = comptable,
            ConseilA = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "conseil.a")),
            ConseilB = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "conseil.b")),
            AdminHttp = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "admin.01")),
            Guichet = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "guichet.01")),
            Compta = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "compta.01"))
        };
    }

    /// <summary>Vide la file d'attente comme la tâche de fond, puis rend tous les e-mails partis depuis le début du test.</summary>
    public async Task<List<(string Adresse, string Sujet, string Message)>> CourrielsPartisAsync()
    {
        await using var portee = Usine.Services.CreateAsyncScope();
        await portee.ServiceProvider.GetRequiredService<FileCourriels>().EnvoyerEnAttenteAsync(CancellationToken.None);
        return Courriels.Envoyes;
    }

    public DateTime Maintenant => Usine.Horloge.GetUtcNow().UtcDateTime;

    /// <summary>Client (et son compte principal) dans le portefeuille de <paramref name="conseiller"/>.</summary>
    public async Task<(Client Client, Compte Compte)> AjouterClientAsync(
        Employe? conseiller, string prenom, string nom, TypeClient type = TypeClient.Particulier, decimal solde = 0m,
        TypeCompte typeCompte = TypeCompte.Courant, string? telephone = null, string? email = null, DateTime? creeLe = null,
        string? piece = null)
    {
        var n = Interlocked.Increment(ref _numero);
        return await Usine.BaseAsync(async db =>
        {
            var client = new Client
            {
                NumeroClient = $"CLI{n:D9}", Prenom = prenom, Nom = nom, Type = type, ConseillerId = conseiller?.Id,
                Telephone = telephone ?? $"+229 01 97 {n / 100:D2} {n % 100:D2} 12", Email = email ?? $"c{n}@test.bj",
                Adresse = $"Cotonou, rue {n}", DateCreation = creeLe ?? Maintenant, Rccm = type == TypeClient.Professionnel ? $"RB/COT/{n}" : null,
                DateNaissance = type == TypeClient.Particulier ? new DateOnly(1990, 5, 17) : null
            };
            if (piece is not null)
            {
                var normalise = StarBank.Domain.Common.Texte.NumeroPiece(piece);
                client.DefinirPiece(TypePiece.Passeport, normalise, Usine.Services.GetRequiredService<IEmpreintePiece>().Calculer(normalise), Maintenant);
            }
            var compte = new Compte
            {
                NumeroCompte = $"SB{n:D14}", Type = typeCompte, Client = client, Intitule = "Compte de test",
                DateOuverture = creeLe ?? Maintenant
            };
            if (solde > 0) compte.Crediter(solde);
            db.Comptes.Add(compte);
            await db.SaveChangesAsync();
            return (client, compte);
        });
    }

    public Task<Compte> AjouterCompteAsync(Client client, TypeCompte type, decimal solde = 0m, DateTime? ouvertLe = null, bool bloque = false) =>
        Usine.BaseAsync(async db =>
        {
            var n = Interlocked.Increment(ref _numero);
            var compte = new Compte
            {
                NumeroCompte = $"SB{n:D14}", Type = type, ClientId = client.Id, Intitule = "Autre compte",
                DateOuverture = ouvertLe ?? Maintenant
            };
            if (solde > 0) compte.Crediter(solde);
            compte.Bloque = bloque;
            db.Comptes.Add(compte);
            await db.SaveChangesAsync();
            return compte;
        });

    /// <summary>Opération déjà exécutée (le solde du compte n'est pas touché : à poser à la création du compte).</summary>
    public Task AjouterOperationAsync(Compte source, TypeTransaction type, decimal montant, DateTime date, Compte? destination = null,
        StatutTransaction statut = StatutTransaction.Executee) =>
        Usine.BaseAsync(async db =>
        {
            var n = Interlocked.Increment(ref _numero);
            var t = new Transaction
            {
                Reference = $"TRX-C{n:D6}", Type = type, Montant = montant, Libelle = type == TypeTransaction.Depot ? "Dépôt d'espèces" : "Opération de test",
                DateOperation = date, CompteSourceId = source.Id, CompteDestinationId = destination?.Id, EmployeId = Guichetier.Id
            };
            if (statut == StatutTransaction.Executee) t.Executer(date);
            else if (statut == StatutTransaction.Validee) t.Valider(Comptable.Id, date);
            db.Transactions.Add(t);
            await db.SaveChangesAsync();
            return 0;
        });

    public Task<AccesEnLigne> AjouterAccesAsync(Client client, EtatAcces etat = EtatAcces.Actif, DateTime? derniereConnexion = null) =>
        Usine.BaseAsync(async db =>
        {
            var acces = new AccesEnLigne { ClientId = client.Id, Etat = etat, ActiveLe = Maintenant.AddDays(-30), DerniereConnexion = derniereConnexion, CodeEmpreinte = "ancienne-empreinte" };
            db.AccesEnLigne.Add(acces);
            await db.SaveChangesAsync();
            return acces;
        });

    public Task<DemandeAccesEnLigne> AjouterDemandeAsync(Client client, DateTime? recueLe = null, string canal = "Application StarBank") =>
        Usine.BaseAsync(async db =>
        {
            var demande = new DemandeAccesEnLigne { ClientId = client.Id, RecueLe = recueLe ?? Maintenant, Canal = canal, IdentiteVerifiee = true };
            db.DemandesAcces.Add(demande);
            await db.SaveChangesAsync();
            return demande;
        });

    public static string Url(Employe conseiller, string suite) => $"api/conseillers/{conseiller.Id}/{suite}";

    public static HttpContent Decision(string motif = "Demande du client confirmée au guichet.") =>
        UsineApi.Xml($"<DecisionAcces><Motif>{motif}</Motif></DecisionAcces>");

    public static Task<HttpResponseMessage> PostAvecCleAsync(HttpClient http, string url, string corps, Guid? cle)
    {
        var requete = new HttpRequestMessage(HttpMethod.Post, url) { Content = UsineApi.Xml(corps) };
        if (cle is { } k) requete.Headers.Add("Idempotency-Key", k.ToString());
        return http.SendAsync(requete);
    }

    public static string Nombre(decimal valeur) => valeur.ToString(CultureInfo.InvariantCulture);

    public static async Task<XElement> XmlAsync(HttpResponseMessage reponse, HttpStatusCode attendu = HttpStatusCode.OK)
    {
        var texte = await reponse.Content.ReadAsStringAsync();
        Assert.True(attendu == reponse.StatusCode, $"Attendu {attendu}, reçu {reponse.StatusCode} : {texte}");
        return XElement.Parse(texte);
    }

    public Task<List<JournalAudit>> JournalAsync() =>
        Usine.BaseAsync(db => db.JournauxAudit.AsNoTracking().OrderBy(j => j.Horodatage).ToListAsync());

    public ValueTask DisposeAsync() => new(Task.Run(() => Usine.Dispose()));
}
