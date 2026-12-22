using System.Net;
using System.Text;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Comptabilite.ApiCore;

namespace StarBank.BackOffice.Tests.Comptabilite;

/// <summary>HttpTransactionsEnAttenteApi face à un faux serveur qui renvoie du XML tel que l'API Core l'émet.</summary>
public class HttpTransactionsEnAttenteApiTests
{
    private static readonly Guid Id = Guid.Parse("7a1e0c55-0000-4000-8000-000000088213");
    private static readonly Validateur Comptable = new(Guid.NewGuid(), "compta.01");
    private const string Motif = "Pièces justificatives conformes, signature vérifiée.";

    /// <summary>Jeudi 17 décembre 2026, 10 h 30 en heure de l'agence (UTC+1).</summary>
    private static readonly DateTimeOffset Maintenant = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private sealed class HorlogeFixe(DateTimeOffset maintenant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => maintenant;
    }

    private sealed record Appel(HttpMethod Methode, string Chemin, string Corps);

    private sealed class FauxServeur(Func<Appel, (HttpStatusCode, string)> reponse) : HttpMessageHandler
    {
        public List<Appel> Appels { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            var corps = requete.Content is null ? "" : await requete.Content.ReadAsStringAsync(ct);
            var appel = new Appel(requete.Method, requete.RequestUri!.PathAndQuery, corps);
            Appels.Add(appel);
            var (statut, xml) = reponse(appel);
            return new HttpResponseMessage(statut) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };
        }
    }

    private static (HttpTransactionsEnAttenteApi Api, FauxServeur Serveur) Creer(Func<Appel, (HttpStatusCode, string)> reponse)
    {
        var serveur = new FauxServeur(reponse);
        var api = new HttpTransactionsEnAttenteApi(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }, new HorlogeFixe(Maintenant));
        return (api, serveur);
    }

    private static string EnAttente(string type = "Virement", string saisieLe = "2026-12-17T08:15:00Z") =>
        $"""
        <TransactionEnAttente><Id>{Id}</Id><Reference>TRX-88213</Reference><NumeroCompte>CPT-0074</NumeroCompte><Client>Élodie Dossou</Client>
        <Type>{type}</Type><Montant>3480000.50</Montant><SaisiePar>guichet.01</SaisiePar><SaisieLe>{saisieLe}</SaisieLe></TransactionEnAttente>
        """;

    private static string Decision(string element = "Decision", string statut = "Validee", string decideLe = "2026-12-17T09:00:00Z", string? motif = Motif) =>
        $"""
        <{element}><Id>{Id}</Id><Reference>TRX-88213</Reference><NumeroCompte>CPT-0074</NumeroCompte><Client>Élodie Dossou</Client>
        <Type>Retrait</Type><Montant>90000</Montant><SaisiePar>guichet.01</SaisiePar><SaisieLe>2026-12-17T08:00:00Z</SaisieLe>
        <Statut>{statut}</Statut><DecidePar>compta.02</DecidePar><DecideLe>{decideLe}</DecideLe>{(motif is null ? "<Motif />" : $"<Motif>{motif}</Motif>")}</{element}>
        """;

    private static string Executees() =>
        """
        <OperationsExecutees>
          <Resume><Depots>1</Depots><MontantDepots>100000</MontantDepots><Retraits>1</Retraits><MontantRetraits>30000.50</MontantRetraits></Resume>
          <Elements>
            <Operation><Reference>TRX-2</Reference><NumeroCompte>CPT-0091</NumeroCompte><Client>Élodie Dossou</Client><Type>Retrait</Type>
              <Montant>30000.50</Montant><SaisiePar>guichet.01</SaisiePar><SaisieLe>2026-12-17T08:30:00</SaisieLe></Operation>
            <Operation><Reference>TRX-1</Reference><NumeroCompte>CPT-0091</NumeroCompte><Client>Élodie Dossou</Client><Type>Depot</Type>
              <Montant>100000</Montant><SaisiePar>guichet.01</SaisiePar><SaisieLe>2026-12-17T07:00:00Z</SaisieLe></Operation>
          </Elements>
        </OperationsExecutees>
        """;

    private static string Page(string decisions, int total, int page = 1, int taille = 50) =>
        $"""
        <PageDecisions>{decisions}<Total>{total}</Total><Page>{page}</Page><Taille>{taille}</Taille>
        <Resume><Decisions>12</Decisions><Validees>9</Validees><Rejetees>3</Rejetees><MontantValide>4500000.75</MontantValide></Resume></PageDecisions>
        """;

    private static string Probleme(int statut, string detail, string extension = "") =>
        $"""<problem xmlns="urn:ietf:rfc:7807"><title>Titre</title><status>{statut}</status><detail>{detail}</detail><instance>/api/transactions</instance>{extension}</problem>""";

    // ---------- En attente ----------

    [Fact]
    public async Task Lister_lit_les_transactions_en_attente()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, "<TransactionsEnAttente>" + EnAttente() + EnAttente("Depot") + "</TransactionsEnAttente>"));

        var liste = await api.ListerAsync(Comptable, CancellationToken.None);

        Assert.Equal(HttpMethod.Get, serveur.Appels.Single().Methode);
        Assert.Equal("/api/transactions/en-attente", serveur.Appels.Single().Chemin);
        Assert.Equal(2, liste.Count);
        var t = liste[0];
        Assert.Equal((Id, "TRX-88213", "CPT-0074", "Élodie Dossou"), (t.Id, t.Reference, t.Compte, t.Client));
        Assert.Equal("Virement", t.Operation);
        Assert.Equal("Dépôt", liste[1].Operation);
        Assert.Equal(3_480_000.50m, t.Montant);
        Assert.Equal("guichet.01", t.SaisiePar);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 8, 15, 0, TimeSpan.Zero), t.SaisieLe);
        Assert.Null(t.CompteDestination);
    }

    [Fact]
    public async Task Lister_lit_le_beneficiaire_d_un_virement()
    {
        var virement = EnAttente().Replace("<SaisiePar>",
            "<NumeroCompteDestination>CPT-0203</NumeroCompteDestination><ClientDestination>Rosine Agbo</ClientDestination><SaisiePar>");
        var (api, _) = Creer(_ => (HttpStatusCode.OK, "<TransactionsEnAttente>" + virement + "</TransactionsEnAttente>"));

        var t = (await api.ListerAsync(Comptable, CancellationToken.None)).Single();

        Assert.Equal(("CPT-0203", "Rosine Agbo"), (t.CompteDestination, t.ClientDestination));
    }

    [Fact]
    public async Task Lister_lit_le_libelle_et_le_motif_de_saisie()
    {
        var operation = EnAttente().Replace("<SaisiePar>",
            "<Libelle>Retrait d'espèces · cumul du jour au-delà du seuil</Libelle><MotifSaisie>  Retrait exceptionnel, pièces vérifiées.  </MotifSaisie><SaisiePar>");
        var (api, _) = Creer(_ => (HttpStatusCode.OK, "<TransactionsEnAttente>" + operation + "</TransactionsEnAttente>"));

        var t = (await api.ListerAsync(Comptable, CancellationToken.None)).Single();

        Assert.Equal("Retrait d'espèces · cumul du jour au-delà du seuil", t.Libelle);
        Assert.Equal("Retrait exceptionnel, pièces vérifiées.", t.MotifSaisie);
    }

    [Fact]
    public async Task Lister_sans_libelle_ni_motif_donne_null()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.OK, "<TransactionsEnAttente>" + EnAttente() + "</TransactionsEnAttente>"));

        var t = (await api.ListerAsync(Comptable, CancellationToken.None)).Single();

        Assert.Null(t.Libelle);
        Assert.Null(t.MotifSaisie);
    }

    [Fact]
    public async Task Lister_une_liste_vide_donne_une_liste_vide()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.OK, "<TransactionsEnAttente />"));

        Assert.Empty(await api.ListerAsync(Comptable, CancellationToken.None));
    }

    [Fact]
    public async Task Une_panne_de_l_api_reste_une_exception()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.InternalServerError, Probleme(500, "Erreur")));

        var e = await Assert.ThrowsAsync<ApiCoreException>(() => api.ListerAsync(Comptable, CancellationToken.None));
        Assert.Equal(HttpStatusCode.InternalServerError, e.Statut);
    }

    // ---------- Décider ----------

    [Fact]
    public async Task Valider_envoie_le_motif_et_rend_Faite()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, "<Transaction />"));

        var issue = await api.DeciderAsync(Comptable, Id, DecisionTransaction.Valider, Motif, CancellationToken.None);

        Assert.Equal(IssueDecision.Faite, issue);
        var appel = serveur.Appels.Single();
        Assert.Equal(HttpMethod.Post, appel.Methode);
        Assert.Equal($"/api/transactions/{Id}/valider", appel.Chemin);
        Assert.Contains($"<Decision><Motif>{Motif}</Motif></Decision>", appel.Corps);
    }

    [Fact]
    public async Task Rejeter_envoie_le_motif_dans_un_rejet()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, "<Transaction />"));

        var issue = await api.DeciderAsync(Comptable, Id, DecisionTransaction.Rejeter, Motif, CancellationToken.None);

        Assert.Equal(IssueDecision.Faite, issue);
        Assert.Equal($"/api/transactions/{Id}/rejeter", serveur.Appels.Single().Chemin);
        Assert.Contains($"<Rejet><Motif>{Motif}</Motif></Rejet>", serveur.Appels.Single().Corps);
    }

    [Theory]
    [InlineData(422, "QuatreYeux", IssueDecision.QuatreYeux)]
    [InlineData(422, "DejaTraitee", IssueDecision.DejaTraitee)]
    [InlineData(409, null, IssueDecision.DejaTraitee)]
    [InlineData(404, null, IssueDecision.Introuvable)]
    public async Task Les_refus_de_l_api_deviennent_des_issues(int statut, string? code, IssueDecision attendue)
    {
        var (api, _) = Creer(_ => ((HttpStatusCode)statut, Probleme(statut, "Refus de l'API",
            code is null ? "" : $"<code>{code}</code>")));

        Assert.Equal(attendue, await api.DeciderAsync(Comptable, Id, DecisionTransaction.Valider, Motif, CancellationToken.None));
    }

    [Fact]
    public async Task Un_autre_refus_metier_reste_une_exception_avec_le_message_de_l_api()
    {
        var (api, _) = Creer(_ => (HttpStatusCode.UnprocessableEntity, Probleme(422, "Solde insuffisant sur le compte CPT-0074.")));

        var e = await Assert.ThrowsAsync<ApiCoreException>(() =>
            api.DeciderAsync(Comptable, Id, DecisionTransaction.Valider, Motif, CancellationToken.None));
        Assert.True(e.EstRefusMetier);
        Assert.Equal("Solde insuffisant sur le compte CPT-0074.", e.Probleme?.Detail);
    }

    [Fact]
    public async Task Un_acces_refuse_ou_une_panne_restent_des_exceptions()
    {
        foreach (var statut in new[] { HttpStatusCode.Forbidden, HttpStatusCode.InternalServerError })
        {
            var (api, _) = Creer(_ => (statut, Probleme((int)statut, "Refus")));
            await Assert.ThrowsAsync<ApiCoreException>(() =>
                api.DeciderAsync(Comptable, Id, DecisionTransaction.Rejeter, Motif, CancellationToken.None));
        }
    }

    // ---------- Historique ----------

    [Theory]
    [InlineData(PeriodeHistorique.Aujourdhui, "2026-12-17T00%3A00%3A00.0000000%2B01%3A00", "2026-12-18T00%3A00%3A00.0000000%2B01%3A00")]
    [InlineData(PeriodeHistorique.SeptJours, "2026-12-11T00%3A00%3A00.0000000%2B01%3A00", "2026-12-18T00%3A00%3A00.0000000%2B01%3A00")]
    [InlineData(PeriodeHistorique.TrenteJours, "2026-11-18T00%3A00%3A00.0000000%2B01%3A00", "2026-12-18T00%3A00%3A00.0000000%2B01%3A00")]
    public async Task L_historique_demande_la_periode_en_heure_de_l_agence(PeriodeHistorique periode, string depuis, string jusqua)
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Page("", 0)));

        await api.ListerHistoriqueAsync(Comptable, new RechercheHistorique(periode, FiltreDecisions.Toutes, null, 1, 25), CancellationToken.None);

        var chemin = serveur.Appels.Single().Chemin;
        Assert.StartsWith("/api/transactions/decisions?", chemin);
        Assert.Contains("depuis=" + depuis, chemin);
        Assert.Contains("jusqua=" + jusqua, chemin);
        Assert.Contains("page=1&taille=25", chemin);
        Assert.DoesNotContain("statut=", chemin);
        Assert.DoesNotContain("q=", chemin);
    }

    [Fact]
    public async Task L_historique_transmet_le_statut_et_la_recherche_et_convertit_la_page()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Page(Decision(statut: "Rejetee") + Decision(statut: "Validee", motif: null), 2)));

        var page = await api.ListerHistoriqueAsync(Comptable,
            new RechercheHistorique(PeriodeHistorique.SeptJours, FiltreDecisions.Rejetees, " Élodie & fils ", 1, 50), CancellationToken.None);

        var chemin = serveur.Appels.Single().Chemin;
        Assert.Contains("statut=Rejetee", chemin);
        Assert.Contains("q=%C3%89lodie%20%26%20fils", chemin);
        Assert.Equal((2, 1, 50), (page.Total, page.Page, page.Taille));
        Assert.Equal(new ResumeHistorique(12, 9, 3, 4_500_000.75m), page.Resume);
        var d = page.Decisions[0];
        Assert.Equal(DecisionTransaction.Rejeter, d.Decision);
        Assert.Equal("Retrait", d.Operation);
        Assert.Equal("compta.02", d.DecidePar);
        Assert.Equal(Motif, d.Motif);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero), d.DecideLe);
        Assert.Equal(DecisionTransaction.Valider, page.Decisions[1].Decision);
        Assert.Equal("", page.Decisions[1].Motif);
    }

    [Fact]
    public async Task Une_page_au_dela_de_la_derniere_rend_la_derniere()
    {
        var (api, serveur) = Creer(a => a.Chemin.Contains("page=9&")
            ? (HttpStatusCode.OK, Page("", 3, page: 9, taille: 2))
            : (HttpStatusCode.OK, Page(Decision(), 3, page: 2, taille: 2)));

        var page = await api.ListerHistoriqueAsync(Comptable,
            new RechercheHistorique(PeriodeHistorique.SeptJours, FiltreDecisions.Toutes, null, 9, 2), CancellationToken.None);

        Assert.Equal(2, serveur.Appels.Count);
        Assert.Contains("page=2&taille=2", serveur.Appels[1].Chemin);
        Assert.Equal(2, page.Page);
        Assert.Single(page.Decisions);
    }

    // ---------- Une décision ----------

    [Fact]
    public async Task Lire_une_decision_la_convertit_et_rend_null_sur_404()
    {
        var (api, serveur) = Creer(_ => (HttpStatusCode.OK, Decision("DecisionTransaction")));
        var d = await api.LireDecisionAsync(Comptable, Id, CancellationToken.None);
        Assert.Equal($"/api/transactions/{Id}/decision", serveur.Appels.Single().Chemin);
        Assert.Equal(("TRX-88213", "compta.02"), (d!.Reference, d.DecidePar));

        var (introuvable, _) = Creer(_ => (HttpStatusCode.NotFound, Probleme(404, "Introuvable")));
        Assert.Null(await introuvable.LireDecisionAsync(Comptable, Id, CancellationToken.None));
    }

    // ---------- État du jour ----------

    [Fact]
    public async Task L_etat_du_jour_d_aujourd_hui_compose_les_decisions_et_les_transactions_en_attente()
    {
        var (api, serveur) = Creer(a => a.Chemin.Contains("en-attente")
            ? (HttpStatusCode.OK, "<TransactionsEnAttente>" + EnAttente() + "</TransactionsEnAttente>")
            : a.Chemin.Contains("executees") ? (HttpStatusCode.OK, Executees())
            : (HttpStatusCode.OK, Page(Decision(decideLe: "2026-12-17T09:00:00Z") + Decision(decideLe: "2026-12-17T07:30:00Z"), 2, taille: 500)));

        var etat = await api.LireEtatDuJourAsync(Comptable, new DateOnly(2026, 12, 17), CancellationToken.None);

        var decisions = serveur.Appels.Single(a => a.Chemin.Contains("decisions"));
        Assert.Contains("depuis=2026-12-17T00%3A00%3A00.0000000%2B01%3A00", decisions.Chemin);
        Assert.Contains("jusqua=2026-12-18T00%3A00%3A00.0000000%2B01%3A00", decisions.Chemin);
        Assert.Contains("taille=500", decisions.Chemin);
        Assert.Equal(new DateOnly(2026, 12, 17), etat.Jour);
        Assert.Equal([new DateTimeOffset(2026, 12, 17, 7, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero)],
            etat.Decisions.Select(d => d.DecideLe));
        Assert.Single(etat.EnAttente!);

        // Espèces du guichet exécutées sans validation : même intervalle [minuit, minuit + 1 jour[ en heure de l'agence.
        var executees = serveur.Appels.Single(a => a.Chemin.Contains("executees"));
        Assert.StartsWith("/api/transactions/executees?", executees.Chemin);
        Assert.Contains("depuis=2026-12-17T00%3A00%3A00.0000000%2B01%3A00", executees.Chemin);
        Assert.Contains("jusqua=2026-12-18T00%3A00%3A00.0000000%2B01%3A00", executees.Chemin);
        var especes = etat.Especes!;
        Assert.Equal((1, 100_000m, 1, 30_000.50m), (especes.Depots, especes.MontantDepots, especes.Retraits, especes.MontantRetraits));
        Assert.Equal(["TRX-2", "TRX-1"], especes.Operations.Select(o => o.Reference));
        Assert.Equal(("Retrait", "CPT-0091", "Élodie Dossou", "guichet.01"),
            (especes.Operations[0].Operation, especes.Operations[0].Compte, especes.Operations[0].Client, especes.Operations[0].SaisiePar));
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 8, 30, 0, TimeSpan.Zero), especes.Operations[0].SaisieLe); // sans fuseau : UTC
        Assert.Equal("Dépôt", especes.Operations[1].Operation);
    }

    [Fact]
    public async Task L_etat_d_un_jour_passe_n_appelle_pas_les_transactions_en_attente()
    {
        var (api, serveur) = Creer(a => a.Chemin.Contains("executees") ? (HttpStatusCode.OK, Executees()) : (HttpStatusCode.OK, Page(Decision(), 1, taille: 500)));

        var etat = await api.LireEtatDuJourAsync(Comptable, new DateOnly(2026, 12, 10), CancellationToken.None);

        Assert.Null(etat.EnAttente);
        Assert.Single(etat.Decisions);
        Assert.DoesNotContain(serveur.Appels, a => a.Chemin.Contains("en-attente"));
    }

    [Fact]
    public async Task L_etat_du_jour_lit_toutes_les_pages()
    {
        var (api, serveur) = Creer(a => a.Chemin.Contains("executees") ? (HttpStatusCode.OK, Executees())
            : a.Chemin.Contains("page=1&")
            ? (HttpStatusCode.OK, Page(Decision() + Decision(), 3, page: 1, taille: 500))
            : (HttpStatusCode.OK, Page(Decision(), 3, page: 2, taille: 500)));

        var etat = await api.LireEtatDuJourAsync(Comptable, new DateOnly(2026, 12, 10), CancellationToken.None);

        Assert.Equal(3, etat.Decisions.Count);
        Assert.Equal(2, serveur.Appels.Count(a => a.Chemin.Contains("decisions")));
    }
}
