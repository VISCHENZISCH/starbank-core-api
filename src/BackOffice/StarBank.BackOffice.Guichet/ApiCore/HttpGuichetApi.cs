using System.Globalization;
using System.Net;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Guichet.ApiCore;

/// <summary>
/// Guichet via l'API Core (api/guichet), en XML avec le jeton du guichetier : l'API ne montre que sa caisse.
/// Le jour de la caisse est le jour de l'agence (UTC+1). Un refus 422 connu (extension « code » du ProblemDetails)
/// devient une issue ou un refus lisible (le « detail » écrit par l'API pour l'employé) ; 404 : compte introuvable ;
/// toute autre erreur, ou un 422 au code inconnu, reste une <see cref="ApiCoreException"/>.
/// Le rejeu d'une clé déjà vue (200) donne le même résultat que la création (201).
/// </summary>
public sealed class HttpGuichetApi(HttpClient http, TimeProvider horloge) : XmlApiClient(http), IGuichetApi
{
    private const string Racine = "api/guichet";

    private static string Iso(DateOnly jour) => jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public Task<CaisseDuJour> LireCaisseAsync(Guichetier guichetier, CancellationToken ct) =>
        LireAncienneCaisseAsync(guichetier, DateOnly.FromDateTime(Format.EnAgence(horloge.GetUtcNow()).DateTime), ct);

    public async Task<CaisseDuJour> LireAncienneCaisseAsync(Guichetier guichetier, DateOnly jour, CancellationToken ct) =>
        Convertir(await GetAsync<CaisseXml>($"{Racine}/caisse?jour={Iso(jour)}", ct));

    public Task<ResultatCaisse> OuvrirCaisseAsync(Guichetier guichetier, decimal fonds, CancellationToken ct) =>
        ChangerCaisseAsync($"{Racine}/caisse/ouvrir", new OuvertureCaisseRequete { FondsOuverture = fonds }, ct);

    public Task<ResultatCaisse> CloturerCaisseAsync(Guichetier guichetier, decimal especesComptees, CancellationToken ct) =>
        ChangerCaisseAsync($"{Racine}/caisse/cloturer", new ClotureCaisseRequete { EspecesComptees = especesComptees }, ct);

    public Task<ResultatCaisse> CloturerAncienneCaisseAsync(Guichetier guichetier, DateOnly jour, decimal especesComptees, string motif, CancellationToken ct) =>
        ChangerCaisseAsync($"{Racine}/caisse/cloturer",
            new ClotureCaisseRequete { EspecesComptees = especesComptees, Jour = Iso(jour), Motif = motif }, ct);

    private async Task<ResultatCaisse> ChangerCaisseAsync<TCorps>(string chemin, TCorps corps, CancellationToken ct)
    {
        try
        {
            return new ResultatCaisse(Convertir(await PostAsync<TCorps, CaisseXml>(chemin, corps, ct)));
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.UnprocessableEntity
                                         && CodeRefus(e) is "CaisseDejaOuverte" or "CaisseFermee" or "CaisseCloturee" or "AncienneCaisseOuverte")
        {
            return new ResultatCaisse(null, Detail(e, "L'API Core a refusé l'opération sur la caisse."));
        }
    }

    public async Task<IReadOnlyList<CompteGuichet>> RechercherComptesAsync(Guichetier guichetier, string? texte, CancellationToken ct)
    {
        var chemin = string.IsNullOrWhiteSpace(texte) ? $"{Racine}/comptes" : $"{Racine}/comptes?q={Uri.EscapeDataString(texte.Trim())}";
        var liste = await GetAsync<ComptesGuichetXml>(chemin, ct);
        return liste.Elements.Select(Convertir).ToList();
    }

    public async Task<CompteGuichet?> LireCompteAsync(Guichetier guichetier, string numero, CancellationToken ct)
    {
        var xml = await GetOuNullSi404Async<CompteGuichetXml>($"{Racine}/comptes/{Uri.EscapeDataString(numero.Trim())}", ct);
        return xml is null ? null : Convertir(xml);
    }

    public async Task<ResultatOperation> EnregistrerAsync(Guichetier guichetier, DemandeOperation demande, CancellationToken ct)
    {
        var corps = new OperationGuichetRequete
        {
            Cle = demande.Cle,
            NumeroCompte = demande.Compte,
            Sens = demande.Sens.ToString(),
            Montant = demande.Montant,
            Motif = demande.Motif,
            Piece = demande.Sens == SensGuichet.Retrait && demande.Piece is { } p
                ? new PieceRequete { Type = p.Type.ToString(), Numero = p.Numero }
                : null,
        };
        try
        {
            var r = await PostAsync<OperationGuichetRequete, ResultatOperationXml>($"{Racine}/operations", corps, ct);
            return new ResultatOperation(r.Statut == "EnAttente" ? IssueOperation.EnAttente : IssueOperation.Executee, r.Reference, r.NouveauSolde);
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return new ResultatOperation(IssueOperation.Introuvable);
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.UnprocessableEntity && CodeRefus(e) is "CaisseFermee" or "CaisseCloturee")
        {
            return new ResultatOperation(IssueOperation.CaisseFermee,
                Refus: Detail(e, "Aucune caisse ouverte : ouvrez la caisse avant toute opération."));
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.UnprocessableEntity
                                         && CodeRefus(e) is "CleUtilisee" or "CompteBloque" or "PieceNonConforme" or "SoldeInsuffisant")
        {
            return new ResultatOperation(IssueOperation.Refusee, Refus: Detail(e, "L'API Core a refusé l'opération."));
        }
        // Tout autre 422 reste une ApiCoreException (EstRefusMetier) : la page affiche son detail.
    }

    private static string? CodeRefus(ApiCoreException e) => e.Probleme?.Extensions.GetValueOrDefault("code");

    private static string Detail(ApiCoreException e, string parDefaut) =>
        string.IsNullOrWhiteSpace(e.Probleme?.Detail) ? parDefaut : e.Probleme!.Detail!;

    // ---------- Conversions ----------

    /// <summary>Les dates de l'API sont en UTC ; sans indication de fuseau, on les lit comme telles.</summary>
    private static DateTimeOffset Instant(DateTime d) =>
        new(d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime(), TimeSpan.Zero);

    private static DateTimeOffset? Instant(string? texte) =>
        DateTimeOffset.TryParse(texte, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.ToUniversalTime() : null;

    private static decimal? Montant(string? texte) =>
        decimal.TryParse(texte, NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? m : null;

    private CaisseDuJour Convertir(CaisseXml c)
    {
        var jour = DateOnly.TryParseExact(c.Jour, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var j)
            ? j
            : DateOnly.FromDateTime(Format.EnAgence(horloge.GetUtcNow()).DateTime);
        var statut = Enum.TryParse<StatutCaisse>(c.Statut, out var s) ? s : StatutCaisse.NonOuverte;
        return new CaisseDuJour(jour, statut, c.FondsOuverture, c.Operations.Select(Convertir).ToList(),
            Instant(c.OuverteLe), Instant(c.ClotureeLe), Montant(c.EspecesComptees), Montant(c.EspecesAttenduesCloture),
            DateOnly.TryParseExact(c.AncienneOuverte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var a) ? a : null,
            Montant(c.EspecesAttendues), c.Reglements.Select(Convertir).ToList());
    }

    private static OperationGuichet Convertir(OperationCaisseXml o) =>
        new(o.Reference, o.NumeroCompte, o.Titulaire,
            o.Sens == "Retrait" ? SensGuichet.Retrait : SensGuichet.Depot, o.Montant,
            Enum.TryParse<StatutOperationGuichet>(o.Statut, out var s) ? s : StatutOperationGuichet.EnAttente,
            Instant(o.SaisieLe), o.Motif, string.IsNullOrWhiteSpace(o.MotifRejet) ? null : o.MotifRejet, Instant(o.DecideLe));

    private static CompteGuichet Convertir(CompteGuichetXml c) =>
        new(c.NumeroCompte, c.Titulaire,
            Enum.TryParse<TypeCompteGuichet>(c.Type, out var t) ? t : TypeCompteGuichet.Courant, c.Solde,
            c.Bloque ? StatutCompteGuichet.Bloque : StatutCompteGuichet.Actif,
            Enum.TryParse<TypePiece>(c.TypePiece, out var tp) && !string.IsNullOrEmpty(c.PieceFin) ? new PieceEnregistree(tp, c.PieceFin) : null,
            Montant(c.DepotInitialAttendu));
}
