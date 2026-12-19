using System.Net;
using System.Text;
using StarBank.BackOffice.Commun.ApiCore;
using StarBank.BackOffice.Commun.ApiCore.TableauDeBord;

namespace StarBank.BackOffice.Tests.TableauDeBord;

/// <summary>HttpTableauDeBordApi face à un faux serveur qui renvoie du XML tel que l'API Core l'émet.</summary>
public class HttpTableauDeBordApiTests
{
    private static readonly Guid Conseiller = Guid.Parse("00000000-0000-4000-8000-0000000000a1");
    private static readonly Guid Client = Guid.Parse("00000000-0000-4000-8000-0000000000c1");

    private sealed class FauxServeur(HttpStatusCode statut, string xml) : HttpMessageHandler
    {
        public List<string> Chemins { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
        {
            Chemins.Add(requete.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(statut) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") });
        }
    }

    private static (HttpTableauDeBordApi Api, FauxServeur Serveur) Creer(HttpStatusCode statut, string xml)
    {
        var serveur = new FauxServeur(statut, xml);
        return (new HttpTableauDeBordApi(new HttpClient(serveur) { BaseAddress = new Uri("https://api-core.test/") }), serveur);
    }

    private static readonly string Reponse =
        $"""
        <TableauDeBord><AuDate>2026-12-19T22:30:00Z</AuDate><Clients>12</Clients><Encours>5400000.50</Encours>
        <VariationEncoursPourcent>-2.5</VariationEncoursPourcent><NouveauxClients>3</NouveauxClients>
        <NouveauxClientsPeriodePrecedente>5</NouveauxClientsPeriodePrecedente><ComptesOuverts>4</ComptesOuverts>
        <ComptesEpargneOuverts>1</ComptesEpargneOuverts><AccesEnLigneActifs>7</AccesEnLigneActifs>
        <SerieEncours><Point><Date>2026-11-30</Date><Encours>5000000</Encours><EnCours>false</EnCours></Point>
        <Point><Date>2026-12-20</Date><Encours>5400000.50</Encours><EnCours>true</EnCours></Point></SerieEncours>
        <Taches><Tache><Type>DemandesAccesEnLigne</Type><Titre>2 demandes d'accès en ligne</Titre><Detail>Plus ancienne : il y a 3 jours</Detail></Tache>
        <Tache><Type>DepotAConfirmer</Type><Titre>Dépôt à confirmer · SB1</Titre><Detail>Koffi Dossou · 250 000 F</Detail><ClientId>{Client}</ClientId></Tache>
        <Tache><Type>Inconnue</Type><Titre>?</Titre><Detail>?</Detail></Tache></Taches>
        <Activites><Activite><Client>Koffi Dossou</Client><Operation>Virement</Operation><NumeroCompte>SB1</NumeroCompte><Montant>150000</Montant>
        <Sens>Credit</Sens><Statut>Validee</Statut><Date>2026-12-19T21:00:00Z</Date></Activite>
        <Activite><Client>Awa</Client><Operation>Retrait</Operation><NumeroCompte></NumeroCompte><Montant>1000</Montant>
        <Sens>Autre</Sens><Statut>Rejetee</Statut><Date>2026-12-19T20:00:00</Date></Activite></Activites></TableauDeBord>
        """;

    [Fact]
    public async Task Lit_le_tableau_avec_la_periode_et_l_echelle_demandees()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK, Reponse);

        var t = await api.LireAsync(Conseiller, PeriodeTableau.Trimestre, EchelleEncours.Annuel, CancellationToken.None);

        Assert.Equal($"/api/conseillers/{Conseiller}/tableau-de-bord?periode=Trimestre&echelle=Annuel", serveur.Chemins.Single());
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 22, 30, 0, TimeSpan.Zero), t.AuDate);
        Assert.Equal((12, 5_400_000.50m, -2.5m, 3, 5, 4, 1, 7),
            (t.Clients, t.Encours, t.VariationEncoursPourcent, t.NouveauxClients, t.NouveauxClientsPeriodePrecedente,
                t.ComptesOuverts, t.ComptesEpargneOuverts, t.AccesEnLigneActifs));
        Assert.False(t.EstVide);
        Assert.Equal([new PointEncours(new DateOnly(2026, 11, 30), 5_000_000m, false), new PointEncours(new DateOnly(2026, 12, 20), 5_400_000.50m, true)],
            t.SerieEncours);
    }

    [Fact]
    public async Task Convertit_taches_et_activites_en_ecartant_ce_qui_est_inconnu()
    {
        var (api, _) = Creer(HttpStatusCode.OK, Reponse);

        var t = await api.LireAsync(Conseiller, PeriodeTableau.Mois, EchelleEncours.Mensuel, CancellationToken.None);

        Assert.Equal([TypeTache.DemandesAccesEnLigne, TypeTache.DepotAConfirmer], t.Taches.Select(x => x.Type)); // la tâche inconnue est écartée
        Assert.Null(t.Taches[0].ClientId);
        Assert.Equal(Client, t.Taches[1].ClientId);
        Assert.Equal("Koffi Dossou · 250 000 F", t.Taches[1].Detail);

        var a = t.Activites;
        Assert.Equal(new ActiviteRecente("Koffi Dossou", "Virement", "SB1", 150_000m, SensOperation.Credit, StatutOperation.Validee,
            new DateTimeOffset(2026, 12, 19, 21, 0, 0, TimeSpan.Zero)), a[0]);
        Assert.Null(a[1].NumeroCompte);
        Assert.Equal(SensOperation.Neutre, a[1].Sens); // sens inconnu : neutre
        Assert.Equal(StatutOperation.Rejetee, a[1].Statut);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 20, 0, 0, TimeSpan.Zero), a[1].Date); // sans fuseau : UTC
    }

    [Fact]
    public async Task L_administrateur_passe_l_identifiant_nul_et_un_portefeuille_vide_est_vide()
    {
        var (api, serveur) = Creer(HttpStatusCode.OK,
            "<TableauDeBord><AuDate>2026-12-19T22:30:00Z</AuDate><Clients>0</Clients><Encours>0</Encours></TableauDeBord>");

        var t = await api.LireAsync(Guid.Empty, PeriodeTableau.Mois, EchelleEncours.Mensuel, CancellationToken.None);

        Assert.Equal($"/api/conseillers/{Guid.Empty}/tableau-de-bord?periode=Mois&echelle=Mensuel", serveur.Chemins.Single());
        Assert.True(t.EstVide);
        Assert.Empty(t.SerieEncours);
        Assert.Empty(t.Taches);
        Assert.Empty(t.Activites);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Une_erreur_de_l_api_devient_une_ApiCoreException(HttpStatusCode statut)
    {
        var (api, _) = Creer(statut, """<problem xmlns="urn:ietf:rfc:7807"><title>Refus</title></problem>""");

        var e = await Assert.ThrowsAsync<ApiCoreException>(() =>
            api.LireAsync(Conseiller, PeriodeTableau.Mois, EchelleEncours.Mensuel, CancellationToken.None));

        Assert.Equal(statut, e.Statut);
    }
}
