using System.Globalization;
using System.Net;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.Formatage;

namespace StarBank.BackOffice.Comptabilite.ApiCore;

/// <summary>
/// Transactions à valider et décisions de la comptabilité via l'API Core (api/transactions), en XML avec le jeton du comptable.
/// Les périodes et les jours se lisent en heure de l'agence (UTC+1) et partent à l'API en intervalles [depuis, jusqua[.
/// Un refus connu de l'API devient une <see cref="IssueDecision"/> (code QuatreYeux, code DejaTraitee ou 409 de concurrence,
/// 404) ; un autre refus métier (422 : solde insuffisant, compte bloqué…), une panne ou toute autre erreur reste une
/// <see cref="ApiCoreException"/>.
/// </summary>
public sealed class HttpTransactionsEnAttenteApi(HttpClient http, TimeProvider horloge) : XmlApiClient(http), ITransactionsEnAttenteApi
{
    /// <summary>Taille maximale d'une page de l'API : l'état du jour la réclame en entier.</summary>
    private const int TailleMax = 500;

    public async Task<IReadOnlyList<TransactionEnAttente>> ListerAsync(Validateur comptable, CancellationToken ct)
    {
        var liste = await GetAsync<TransactionsEnAttenteXml>("api/transactions/en-attente", ct);
        return liste.Elements.Select(Convertir).ToList();
    }

    public async Task<IssueDecision> DeciderAsync(Validateur comptable, Guid transactionId, DecisionTransaction decision, string motif, CancellationToken ct)
    {
        try
        {
            if (decision == DecisionTransaction.Valider)
                await PostSansReponseAsync($"api/transactions/{transactionId}/valider", new ValidationRequete { Motif = motif }, ct);
            else
                await PostSansReponseAsync($"api/transactions/{transactionId}/rejeter", new RejetRequete { Motif = motif }, ct);
            return IssueDecision.Faite;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.NotFound)
        {
            return IssueDecision.Introuvable;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.Conflict)
        {
            return IssueDecision.DejaTraitee; // un autre comptable a décidé (ou modifié un solde) en même temps
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.UnprocessableEntity && CodeRefus(e) == "QuatreYeux")
        {
            return IssueDecision.QuatreYeux;
        }
        catch (ApiCoreException e) when (e.Statut == HttpStatusCode.UnprocessableEntity && CodeRefus(e) == "DejaTraitee")
        {
            return IssueDecision.DejaTraitee;
        }
        // Tout autre 422 (solde insuffisant, compte bloqué…) reste une ApiCoreException (EstRefusMetier) : la page affiche
        // son Probleme.Detail, écrit par l'API pour l'employé.
    }

    private static string? CodeRefus(ApiCoreException e) => e.Probleme?.Extensions.GetValueOrDefault("code");

    public async Task<PageHistorique> ListerHistoriqueAsync(Validateur comptable, RechercheHistorique recherche, CancellationToken ct)
    {
        var (depuis, jusqua) = Fenetre(recherche.Periode, horloge.GetUtcNow());
        var taille = Math.Clamp(recherche.Taille, 1, TailleMax);
        var page = await LireDecisionsAsync(depuis, jusqua, recherche.Filtre, recherche.Texte, Math.Max(1, recherche.Page), taille, ct);

        var pages = Math.Max(1, (int)Math.Ceiling(page.Total / (double)taille));
        if (page.Elements.Count == 0 && page.Total > 0 && page.Page > pages)
            page = await LireDecisionsAsync(depuis, jusqua, recherche.Filtre, recherche.Texte, pages, taille, ct);

        return new PageHistorique(page.Elements.Select(Convertir).ToList(), page.Total, page.Page, page.Taille,
            new ResumeHistorique(page.Resume.Decisions, page.Resume.Validees, page.Resume.Rejetees, page.Resume.MontantValide));
    }

    public async Task<DecisionPassee?> LireDecisionAsync(Validateur comptable, Guid transactionId, CancellationToken ct)
    {
        var xml = await GetOuNullSi404Async<DecisionXml>($"api/transactions/{transactionId}/decision", ct);
        return xml is null ? null : Convertir(xml);
    }

    /// <summary>
    /// L'API n'a pas de route « état du jour » : on prend les décisions de la journée (heure de l'agence) page par page,
    /// dans l'ordre chronologique, les espèces du guichet exécutées sans validation (api/transactions/executees), et pour
    /// aujourd'hui seulement ce qui reste à valider.
    /// </summary>
    public async Task<EtatDuJour> LireEtatDuJourAsync(Validateur comptable, DateOnly jour, CancellationToken ct)
    {
        var debut = new DateTimeOffset(jour.Year, jour.Month, jour.Day, 0, 0, 0, Format.HeureAgence);
        var decisions = new List<DecisionXml>();
        PageDecisionsXml page;
        var numero = 1;
        do
        {
            page = await LireDecisionsAsync(debut, debut.AddDays(1), FiltreDecisions.Toutes, null, numero++, TailleMax, ct);
            decisions.AddRange(page.Elements);
        }
        while (page.Elements.Count > 0 && decisions.Count < page.Total);

        var executees = await GetAsync<OperationsExecuteesXml>(
            "api/transactions/executees?depuis=" + Uri.EscapeDataString(debut.ToString("o", CultureInfo.InvariantCulture))
            + "&jusqua=" + Uri.EscapeDataString(debut.AddDays(1).ToString("o", CultureInfo.InvariantCulture)), ct);

        var aujourdhui = DateOnly.FromDateTime(Format.EnAgence(horloge.GetUtcNow()).DateTime);
        var enAttente = jour == aujourdhui ? await ListerAsync(comptable, ct) : null;
        return new EtatDuJour(jour, decisions.Select(Convertir).OrderBy(d => d.DecideLe).ToList(), enAttente,
            new EspecesGuichet(executees.Resume.Depots, executees.Resume.MontantDepots, executees.Resume.Retraits, executees.Resume.MontantRetraits,
                executees.Elements.Select(Convertir).ToList()));
    }

    /// <summary>Intervalle [depuis, jusqua[ d'une période : aujourd'hui, ou les 7 / 30 derniers jours, aujourd'hui compris.</summary>
    internal static (DateTimeOffset Depuis, DateTimeOffset Jusqua) Fenetre(PeriodeHistorique periode, DateTimeOffset maintenant)
    {
        var l = Format.EnAgence(maintenant);
        var minuit = new DateTimeOffset(l.Year, l.Month, l.Day, 0, 0, 0, Format.HeureAgence);
        var depuis = periode switch
        {
            PeriodeHistorique.Aujourdhui => minuit,
            PeriodeHistorique.TrenteJours => minuit.AddDays(-29),
            _ => minuit.AddDays(-6),
        };
        return (depuis, minuit.AddDays(1));
    }

    private Task<PageDecisionsXml> LireDecisionsAsync(DateTimeOffset depuis, DateTimeOffset jusqua, FiltreDecisions filtre,
        string? texte, int page, int taille, CancellationToken ct)
    {
        var parametres = new List<string>
        {
            "depuis=" + Uri.EscapeDataString(depuis.ToString("o", CultureInfo.InvariantCulture)),
            "jusqua=" + Uri.EscapeDataString(jusqua.ToString("o", CultureInfo.InvariantCulture)),
            "page=" + page.ToString(CultureInfo.InvariantCulture),
            "taille=" + taille.ToString(CultureInfo.InvariantCulture),
        };
        if (filtre != FiltreDecisions.Toutes)
            parametres.Add("statut=" + (filtre == FiltreDecisions.Validees ? "Validee" : "Rejetee"));
        if (!string.IsNullOrWhiteSpace(texte))
            parametres.Add("q=" + Uri.EscapeDataString(texte.Trim()));
        return GetAsync<PageDecisionsXml>("api/transactions/decisions?" + string.Join('&', parametres), ct);
    }

    // ---------- Conversions ----------

    /// <summary>Les dates de l'API sont en UTC ; sans indication de fuseau, on les lit comme telles.</summary>
    private static DateTimeOffset Instant(DateTime d) =>
        new(d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime(), TimeSpan.Zero);

    private static string Operation(string type) => type switch
    {
        "Depot" => "Dépôt",
        "Retrait" => "Retrait",
        "Virement" => "Virement",
        _ => type,
    };

    private static TransactionEnAttente Convertir(TransactionEnAttenteXml t) =>
        new(t.Id, t.Reference, t.NumeroCompte, t.Client, Operation(t.Type), t.Montant, t.SaisiePar, Instant(t.SaisieLe),
            t.NumeroCompteDestination, t.ClientDestination, Texte(t.Libelle), Texte(t.MotifSaisie));

    private static string? Texte(string? valeur) => string.IsNullOrWhiteSpace(valeur) ? null : valeur.Trim();

    private static OperationExecutee Convertir(OperationExecuteeXml o) =>
        new(o.Reference, o.NumeroCompte, o.Client, Operation(o.Type), o.Montant, o.SaisiePar, Instant(o.SaisieLe));

    private static DecisionPassee Convertir(DecisionXml d) =>
        new(d.Id, d.Reference, d.NumeroCompte, d.Client, Operation(d.Type), d.Montant, d.SaisiePar, Instant(d.SaisieLe),
            d.Statut == "Rejetee" ? DecisionTransaction.Rejeter : DecisionTransaction.Valider,
            d.DecidePar, Instant(d.DecideLe), d.Motif ?? string.Empty);
}
