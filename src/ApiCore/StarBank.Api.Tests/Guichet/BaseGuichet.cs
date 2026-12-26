using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarBank.Api.Tests.Auth;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Api.Tests.Transactions;
using StarBank.Application.Abstractions;
using StarBank.Domain.Common;
using StarBank.Domain.Entities;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Guichet;

/// <summary>Contexte commun des tests du guichet : un guichetier, un comptable, un compte avec pièce enregistrée.</summary>
internal sealed class ContexteGuichet : IAsyncDisposable
{
    public const string NumeroPiece = "AB123456";

    public required UsineApi Usine { get; init; }
    public required HttpClient Guichet { get; init; }
    public required HttpClient Comptable { get; init; }
    public required Employe Guichetier { get; init; }
    public required Compte Compte { get; init; }

    /// <param name="reglage">Réglage de l'usine avant son démarrage (services supplémentaires…).</param>
    public static async Task<ContexteGuichet> CreerAsync(decimal solde = 5_000_000m, Action<UsineApi>? reglage = null, UsineApi? base_ = null)
    {
        var usine = base_ ?? new UsineApi();
        reglage?.Invoke(usine);
        var guichetier = await usine.AjouterEmployeAsync("guichet.01", Role.Guichetier);
        await usine.AjouterEmployeAsync("compta.01", Role.Comptable);
        var compte = await usine.AjouterCompteAsync("Élodie", "Dossou", solde);
        await usine.DefinirPieceAsync(compte.ClientId, TypePiece.Passeport, NumeroPiece);
        return new ContexteGuichet
        {
            Usine = usine,
            Guichet = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "guichet.01")),
            Comptable = usine.ClientXml(await ConnexionTests.JetonAsync(usine, "compta.01")),
            Guichetier = guichetier,
            Compte = compte
        };
    }

    public async Task<HttpResponseMessage> OuvrirAsync(decimal fonds = 5_000_000m) =>
        await Guichet.PostAsync("api/guichet/caisse/ouvrir",
            UsineApi.Xml($"<OuvertureCaisse><FondsOuverture>{Nombre(fonds)}</FondsOuverture></OuvertureCaisse>"));

    public async Task OuvrirEtVerifierAsync(decimal fonds = 5_000_000m) =>
        Assert.Equal(HttpStatusCode.OK, (await OuvrirAsync(fonds)).StatusCode);

    public Task<HttpResponseMessage> OperationAsync(
        Guid cle, string sens, decimal montant, string? motif = null, string? piece = null, string? numeroCompte = null,
        HttpClient? client = null) =>
        (client ?? Guichet).PostAsync("api/guichet/operations", UsineApi.Xml(
            $"<OperationGuichet><Cle>{cle}</Cle><NumeroCompte>{numeroCompte ?? Compte.NumeroCompte}</NumeroCompte>"
            + $"<Sens>{sens}</Sens><Montant>{Nombre(montant)}</Montant>"
            + (motif is null ? "" : $"<Motif>{motif}</Motif>")
            + (piece is null ? "" : $"<Piece><Type>Passeport</Type><Numero>{piece}</Numero></Piece>")
            + "</OperationGuichet>"));

    public static string Nombre(decimal valeur) => valeur.ToString(CultureInfo.InvariantCulture);

    public Task<decimal> SoldeAsync() =>
        Usine.BaseAsync(async db => (await db.Comptes.AsNoTracking().SingleAsync(c => c.Id == Compte.Id)).Solde);

    public ValueTask DisposeAsync() => Usine is UsinePostgres ? Usine.DisposeAsync() : new(Task.Run(() => Usine.Dispose()));
}

internal static class OutilsGuichet
{
    public const string MotifLong = "Retrait exceptionnel demandé par le client, pièces vérifiées.";

    /// <summary>Enregistre la pièce du client (empreinte et 4 derniers caractères), comme le ferait le Conseil.</summary>
    public static Task DefinirPieceAsync(this UsineApi usine, Guid clientId, TypePiece type, string numero) =>
        usine.BaseAsync(async db =>
        {
            var empreintes = usine.Services.GetRequiredService<IEmpreintePiece>();
            var client = await db.Clients.SingleAsync(c => c.Id == clientId);
            var normalise = Texte.NumeroPiece(numero);
            client.DefinirPiece(type, normalise, empreintes.Calculer(normalise));
            await db.SaveChangesAsync();
            return 0;
        });

    public static async Task<(HttpStatusCode Statut, string? Code, string? Detail)> RefusAsync(HttpResponseMessage reponse)
    {
        var xml = await UsineApi.LireXmlAsync(reponse);
        return (reponse.StatusCode, xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "code")?.Value, UsineApi.Valeur(xml, "detail"));
    }
}
